using System.Buffers.Binary;
using System.IO;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace IToriBridge.Core;

/// <summary>Checks ITB3 client tokens: must be a valid, unblocked token of the same account this PC is signed in with (GET /api/auth/me).</summary>
public sealed class TokenValidator
{
    private readonly ApiClient _api;
    private readonly Func<string?> _ownToken;
    private readonly Dictionary<string, (bool Ok, string Code, DateTime Until)> _cache = new();
    private string? _ownUserId;
    private DateTime _ownAt = DateTime.MinValue;

    public TokenValidator(ApiClient api, Func<string?> ownToken) { _api = api; _ownToken = ownToken; }

    public void Reset() { lock (_cache) { _cache.Clear(); _ownUserId = null; } }

    public static string Message(string code) => code switch
    {
        "UNAUTHORIZED" => Loc.T("Itb3ErrUnauth"),
        "ACCOUNT_MISMATCH" => Loc.T("Itb3ErrMismatch"),
        "ACCOUNT_BLOCKED" => Loc.T("ErrBlocked"),
        "SERVER_UNREACHABLE" => Loc.T("Itb3ErrServerUnreach"),
        "UNKNOWN_DEVICE" => Loc.T("Itb3ErrUnknownDev"),
        "DEVICE_LIMIT" => Loc.T("Itb3ErrDevLimit"),
        "BUSY" => Loc.T("Itb3ErrBusy"),
        "BRIDGE_STOPPED" => Loc.T("Itb3ErrStopped"),
        "BAD_REQUEST" => Loc.T("Itb3ErrBadReq"),
        _ => Loc.T("Itb3ErrGeneric"),
    };

    private async Task<string?> OwnUserIdAsync(CancellationToken ct)
    {
        lock (_cache) if (_ownUserId != null && DateTime.UtcNow - _ownAt < TimeSpan.FromMinutes(30)) return _ownUserId;
        var tok = _ownToken();
        if (tok == null) return null;
        var me = await _api.MeAsync(tok, ct);
        if (!me.Ok || me.UserId == null) return null;
        lock (_cache) { _ownUserId = me.UserId; _ownAt = DateTime.UtcNow; }
        return me.UserId;
    }

    public async Task<(bool Ok, string Code)> ValidateAsync(string? token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 4096) return (false, "UNAUTHORIZED");
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        lock (_cache)
            if (_cache.TryGetValue(key, out var c) && c.Until > DateTime.UtcNow) return (c.Ok, c.Code);
        var own = _ownToken();
        if (own != null && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(own), Encoding.UTF8.GetBytes(token)))
        {
            Remember(key, true, "OK", TimeSpan.FromMinutes(10));
            return (true, "OK");
        }
        var ownId = await OwnUserIdAsync(ct);
        if (ownId == null) return (false, "SERVER_UNREACHABLE");
        var me = await _api.MeAsync(token, ct);
        if (me.Error == ApiError.Network || me.Error == ApiError.Server) return (false, "SERVER_UNREACHABLE");
        if (me.Error == ApiError.Blocked) { Remember(key, false, "ACCOUNT_BLOCKED", TimeSpan.FromMinutes(1)); return (false, "ACCOUNT_BLOCKED"); }
        if (!me.Ok || me.UserId == null) { Remember(key, false, "UNAUTHORIZED", TimeSpan.FromMinutes(1)); return (false, "UNAUTHORIZED"); }
        if (me.UserId != ownId) { Remember(key, false, "ACCOUNT_MISMATCH", TimeSpan.FromMinutes(1)); return (false, "ACCOUNT_MISMATCH"); }
        Remember(key, true, "OK", TimeSpan.FromMinutes(10));
        return (true, "OK");
    }

    private void Remember(string key, bool ok, string code, TimeSpan ttl)
    {
        lock (_cache)
        {
            if (_cache.Count > 256) _cache.Clear();
            _cache[key] = (ok, code, DateTime.UtcNow + ttl);
        }
    }
}

/// <summary>ITB3 live stream endpoint (shares the relay port; RelayEngine hands over sockets that start with "ITB3").</summary>
public sealed class Itb3Server
{
    public const int MaxClients = 24;
    private readonly TapSessionManager _tap;
    private readonly TokenValidator _tokens;
    private int _clients;
    public int Clients => Volatile.Read(ref _clients);
    public event Action<string, string>? ClientEvent; // (peer, text)

    public Itb3Server(TapSessionManager tap, TokenValidator tokens) { _tap = tap; _tokens = tokens; }

    /// <summary>Runs one ITB3 connection after the 8-byte header was read. Owns <paramref name="net"/> until it returns.</summary>
    public async Task HandleAsync(NetworkStream net, int jsonLength, string peer, CancellationToken ct)
    {
        Itb3.Hello? hello;
        using (var hs = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            hs.CancelAfter(3000);
            var json = new byte[jsonLength];
            try { await net.ReadExactlyAsync(json, hs.Token); } catch { return; }
            hello = Itb3.ParseHello(json);
        }
        if (hello == null || string.IsNullOrWhiteSpace(hello.DeviceId)) { await RejectAsync(net, "BAD_REQUEST", ct); return; }
        if (!_tap.Running) { await RejectAsync(net, "BRIDGE_STOPPED", ct); return; }
        var (ok, code) = await _tokens.ValidateAsync(hello.Token, ct);
        if (!ok) { await RejectAsync(net, code, ct); return; }
        var id = hello.DeviceId!;
        var phone = _tap.Find(id);
        if (phone == null) { await RejectAsync(net, "UNKNOWN_DEVICE", ct); return; }
        if (!_tap.IsAllowed(id)) { await RejectAsync(net, "DEVICE_LIMIT", ct); return; }
        if (Interlocked.Increment(ref _clients) > MaxClients) { Interlocked.Decrement(ref _clients); await RejectAsync(net, "BUSY", ct); return; }
        try
        {
            var st = _tap.Status(id);
            var accept = new Itb3.Accept
            {
                Width = st.Width, Height = st.Height, Codec = st.Codec, DeviceName = phone.Name, DeviceId = id,
                Orientation = st.Orientation, State = st.State, Server = "pc/" + BridgeDefaults.AppVersion,
            };
            await net.WriteAsync(Itb3.EncodeAccept(accept), ct);
            ClientEvent?.Invoke(peer, Loc.F("Itb3EvtConnected", phone.Name));
            using var link = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var sink = new ClientSink { NeedKeyframe = () => _tap.Resync(id, "viewer fell behind") };
            var writer = sink.RunWriterAsync(net, link.Token);
            var sub = _tap.Subscribe(id, sink);
            for (int i = 0; sub == null && i < 5 && !ct.IsCancellationRequested; i++)
            {
                try { await Task.Delay(1000, ct); } catch { break; }
                sub = _tap.Subscribe(id, sink);
            }
            if (sub == null) await RejectLateAsync(sink, id);
            // fix13: a main-iPhone viewer attached -> drop the virtual keyboard so touch typing gets the stock keyboard.
            else _tap.DetachKeyboard(id, "viewer attached");
            using (sub)
            {
                try { await ReadLoopAsync(net, id, sink, link.Token); }
                catch { }
                link.Cancel();
            }
            try { await writer; } catch { }
        }
        finally
        {
            Interlocked.Decrement(ref _clients);
            ClientEvent?.Invoke(peer, Loc.T("Itb3EvtClosed"));
        }
    }

    private Task RejectLateAsync(ClientSink sink, string id)
    {
        sink.Post(Itb3.Status, JsonSerializer.SerializeToUtf8Bytes(new Itb3.StatusMessage { DeviceId = id, State = "connecting", Message = Loc.T("Itb3StatusPreparing") }, Itb3.Json), false);
        return Task.CompletedTask;
    }

    private static async Task RejectAsync(NetworkStream net, string code, CancellationToken ct)
    {
        try { await net.WriteAsync(Itb3.EncodeReject(code, TokenValidator.Message(code)), ct); } catch { }
    }

    private async Task ReadLoopAsync(NetworkStream net, string id, ClientSink sink, CancellationToken ct)
    {
        int? finger = null;
        long lastReplay = Environment.TickCount64; // Subscribe just replayed the GOP
        while (!ct.IsCancellationRequested)
        {
            (byte Type, byte[] Payload)? f;
            using (var idle = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                idle.CancelAfter(30000);
                f = await Itb3.ReadFrameAsync(net, fromClient: true, idle.Token).ConfigureAwait(false);
            }
            if (f == null) return;
            var (type, payload) = f.Value;
            switch (type)
            {
                case Itb3.Ping:
                    sink.Post(Itb3.Pong, payload.Length <= 64 ? payload : payload[..64], false);
                    break;
                case Itb3.RequestKeyframe:
                    // The app asks right after ITB3OK and on every undecodable frame: replaying the whole GOP each time
                    // floods slow (LTE) links. Subscribe already replayed it; allow at most one replay per 2.5 s.
                    if (Environment.TickCount64 - lastReplay < 2500) break;
                    lastReplay = Environment.TickCount64;
                    _tap.ResendKeyframe(id, sink);
                    break;
                case Itb3.Touch:
                {
                    var t = Parse<Itb3.TouchCommand>(payload);
                    if (t == null) break;
                    if (t.Phase == 0) { if (finger != null && finger != t.Id) break; finger = t.Id; }
                    else if (finger != null && finger != t.Id) break;
                    // fix13: detach before the touch is delivered, so the field this touch focuses opens the stock keyboard.
                    _tap.DetachKeyboard(id, "viewer touch");
                    _tap.SendTouch(id, t.Phase, t.X, t.Y);
                    if (t.Phase is 2 or 3 or 4) finger = null;
                    break;
                }
                case Itb3.Button:
                {
                    var b = Parse<Itb3.ButtonCommand>(payload);
                    if (b?.Button != null) _tap.SendHardwareButton(id, b.Button);
                    break;
                }
                case Itb3.Keyboard:
                {
                    var k = Parse<Itb3.KeyboardCommand>(payload);
                    if (k?.Phase == 3) _tap.SendKeyPhase(id, 3, 0, 0);
                    else if (k?.Usage is ushort usage && usage != 0) _tap.SendKeyPhase(id, k.Phase is 1 or 2 or 4 ? k.Phase.Value : 4, usage, k.Mods ?? 0);
                    else if (!string.IsNullOrEmpty(k?.Text)) _tap.SendKeyboard(id, k.Text.Length > 512 ? k.Text[..512] : k.Text);
                    break;
                }
            }
        }
    }

    private static T? Parse<T>(byte[] p) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(p, Itb3.Json); } catch { return null; }
    }
}

/// <summary>
/// Per-client outbound queue. Never blocks the engine: when a client falls behind, queued HEVC frames are dropped and
/// the stream resumes at the next IDR (status/still/pong are kept in order).
/// </summary>
public sealed class ClientSink : IFrameSink
{
    private readonly object _lock = new();
    private readonly Queue<(byte Type, byte[] Payload, bool Sync, long At)> _q = new();
    private readonly SemaphoreSlim _signal = new(0, int.MaxValue);
    private long _queuedHevcBytes;
    private int _queuedHevc;
    private bool _waitSync;
    private bool _closed;
    private long _nextWaitSyncRetryAt;
    // Live backlog: at most ~2 s old (48 frames ~= 1 s at 50 fps), and never more than MaxQueuedFrames / MaxQueuedBytes.
    // A GOP replay (up to PhoneLink.GopMaxFrames = 360 frames, 1.5 MB) arrives as one burst in a few ms, so it is
    // judged by size only: the old 48-frame cap dropped it and left the viewer frozen (iPhone Air on the main iPhone).
    public const long MaxQueuedBytes = 3L * 1024 * 1024;
    public const int MaxQueuedFrames = 512;          // hard cap, above the 360-frame GOP cache
    public const int LiveBacklogFrames = 48;         // frames older than LiveBacklogMs count against this
    public const int LiveBacklogMs = 2000;
    private int _maxQueuedFrames = MaxQueuedFrames;
    private int _liveBacklogFrames = LiveBacklogFrames;
    private int _liveBacklogMs = LiveBacklogMs;
    public int EffectiveMaxQueuedFrames { get { lock (_lock) return _maxQueuedFrames; } }
    public int EffectiveLiveBacklogFrames { get { lock (_lock) return _liveBacklogFrames; } }
    public int EffectiveLiveBacklogMs { get { lock (_lock) return _liveBacklogMs; } }

    /// <summary>v2.1.2: Applies per-phone performance mode queue policy live without dropping the viewer.</summary>
    public void ApplyProfile(PhonePerfProfile profile)
    {
        if (profile == null) return;
        lock (_lock)
        {
            _maxQueuedFrames = Math.Max(64, profile.ViewerMaxQueuedFrames);
            _liveBacklogFrames = Math.Max(4, profile.ViewerLiveBacklogFrames);
            _liveBacklogMs = Math.Max(100, profile.ViewerLiveBacklogMs);
        }
    }
    /// <summary>While waiting for an IDR, re-ask for a resync this often (Resync itself is rate-limited to 8 s).</summary>
    public const int WaitSyncRetryMs = 2000;
    /// <summary>Clock in ms; replaceable for tests.</summary>
    public Func<long> Clock { get; set; } = static () => Environment.TickCount64;
    /// <summary>Called (off the engine thread) when frames were dropped and the viewer waits for an IDR.</summary>
    public Action? NeedKeyframe { get; set; }
    public long Dropped { get; private set; }
    public long SentFrames { get; private set; }
    public long SentBytes { get; private set; }
    public int QueuedHevc { get { lock (_lock) return _queuedHevc; } }
    public bool WaitingForSync { get { lock (_lock) return _waitSync; } }

    private void AskKeyframe()
    {
        var cb = NeedKeyframe;
        if (cb != null) _ = Task.Run(cb);
    }

    /// <summary>Queued HEVC frames that have waited longer than LiveBacklogMs (the writer is not keeping up).</summary>
    private int OldHevcFrames(long now)
    {
        int n = 0;
        foreach (var x in _q)
            if (x.Type == Itb3.HevcAccessUnit && now - x.At > _liveBacklogMs) n++;
        return n;
    }

    public void Post(byte type, byte[] payload, bool hevcSync)
    {
        lock (_lock)
        {
            if (_closed) return;
            long now = Clock();
            if (type == Itb3.HevcAccessUnit)
            {
                if (_waitSync && !hevcSync)
                {
                    Dropped++;
                    // The first request may have been swallowed by the resync rate limit: keep asking until an IDR arrives.
                    if (now >= _nextWaitSyncRetryAt)
                    {
                        _nextWaitSyncRetryAt = now + WaitSyncRetryMs;
                        AskKeyframe();
                    }
                    return;
                }
                _waitSync = false;
                bool tooBig = _queuedHevcBytes + payload.Length > MaxQueuedBytes || _queuedHevc + 1 > _maxQueuedFrames;
                bool tooOld = _queuedHevc + 1 > _liveBacklogFrames && OldHevcFrames(now) >= _liveBacklogFrames;
                if (tooBig || tooOld)
                {
                    // Too far behind: drop every queued HEVC frame, keep the rest, resume at an IDR.
                    var keep = _q.Where(x => x.Type != Itb3.HevcAccessUnit).ToList();
                    Dropped += _q.Count - keep.Count;
                    _q.Clear();
                    foreach (var k in keep) _q.Enqueue(k);
                    _queuedHevcBytes = 0; _queuedHevc = 0;
                    if (!hevcSync)
                    {
                        _waitSync = true; Dropped++;
                        _nextWaitSyncRetryAt = now + WaitSyncRetryMs;
                        AskKeyframe();
                        return;
                    }
                }
                _queuedHevcBytes += payload.Length; _queuedHevc++;
            }
            else if (_q.Count > 4096) return; // pathological: a dead client that never reads
            _q.Enqueue((type, payload, hevcSync, now));
        }
        _signal.Release();
    }

    public async Task RunWriterAsync(Stream net, CancellationToken ct)
    {
        var head = new byte[5];
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await _signal.WaitAsync(ct).ConfigureAwait(false);
                (byte Type, byte[] Payload, bool Sync, long At) item;
                lock (_lock)
                {
                    if (_q.Count == 0) continue;
                    item = _q.Dequeue();
                    if (item.Type == Itb3.HevcAccessUnit) { _queuedHevcBytes -= item.Payload.Length; _queuedHevc--; }
                }
                // One write per frame (header + payload) so NoDelay does not emit a separate 5-byte segment.
                var pkt = new byte[5 + item.Payload.Length];
                pkt[0] = item.Type;
                BinaryPrimitives.WriteUInt32BigEndian(pkt.AsSpan(1), (uint)item.Payload.Length);
                item.Payload.CopyTo(pkt, 5);
                await net.WriteAsync(pkt, ct).ConfigureAwait(false);
                if (item.Type == Itb3.HevcAccessUnit) { SentFrames++; SentBytes += pkt.Length; }
            }
        }
        finally { lock (_lock) { _closed = true; _q.Clear(); } }
    }

    /// <summary>Test helper: drains what is queued now.</summary>
    public List<(byte Type, byte[] Payload, bool Sync)> Drain()
    {
        lock (_lock)
        {
            var l = _q.Select(x => (x.Type, x.Payload, x.Sync)).ToList();
            _q.Clear(); _queuedHevc = 0; _queuedHevcBytes = 0;
            return l;
        }
    }
}
