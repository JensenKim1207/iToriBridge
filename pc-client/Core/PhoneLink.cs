using static IToriBridge.Core.TapEngineNative;

namespace IToriBridge.Core;

/// <summary>One allowed sub-iPhone: keeps a live-control session up (auto-reconnect), caches HEVC/PNG for new viewers, takes preview screenshots.</summary>
internal sealed class PhoneLink
{
    private readonly TapSessionManager _m;
    private readonly PairedPhone _p;
    private readonly object _state = new();
    private readonly List<IFrameSink> _sinks = new();
    private readonly SemaphoreSlim _shotKick = new(0, 1);
    private CancellationTokenSource? _cts;

    public string Id { get; }
    public PhoneState State { get; private set; } = PhoneState.Searching;
    private string _detail = Loc.T("DetailSearching");
    private string _address = "";
    private RemoteTarget? _activeTarget;
    private PhonePerfProfile _profile = PhonePerfProfile.Performance;
    private int _transportSwitch;
    public bool IsConnected => State is PhoneState.Streaming or PhoneState.Preview;
    public bool HasActiveSession { get { lock (_state) return _live != null && _activeTarget != null; } }
    public bool ActiveIsUsb { get { lock (_state) return _activeTarget?.Usb ?? false; } }
    public string ActiveEndpoint { get { lock (_state) return _activeTarget?.Display ?? ""; } }
    /// <summary>The live session once its input services are ready (null otherwise).</summary>
    public EngineSession? Control { get; private set; }

    // fix13: true when keyboard input was sent since the last main-iPhone detach, i.e. the engine may hold a
    // virtual keyboard. Starts true so the first viewer attach always asks the engine to detach.
    private int _keyboardMaybeAttached = 1;
    public void NoteKeyboardInput() => Volatile.Write(ref _keyboardMaybeAttached, 1);
    public bool TakeKeyboardDetachRequest() => Interlocked.Exchange(ref _keyboardMaybeAttached, 0) == 1;

    // media state (guarded by _state)
    private byte[]? _vps, _sps, _pps;
    private ulong _revision;
    private int _w, _h;
    private uint _orientation;
    private bool _hevc;
    private readonly List<byte[]> _gop = new();
    private long _gopBytes;
    private bool _gopValid;
    /// <summary>True after this live session has delivered an IDR. Until then a preview keyframe request must not cancel the session that is about to produce that IDR.</summary>
    private bool _syncSeenThisSession;
    private byte[]? _still;
    private DateTime? _lastFrameAt;
    private long _lastHevcTick;
    private readonly VideoStallWatchdog _stallWatch = new();
    // The sub-iPhone encoder sends an IDR only when the stream starts (measured on Tori: idr=0 for minutes afterwards),
    // so a late viewer can decode only from a replay of the GOP since that IDR. Keep it while a replay is still cheap on
    // LTE; past that, restart the stream (Resync) to get a fresh IDR instead of flooding the viewer.
    private const int GopMaxFrames = 360;
    private const long GopMaxBytes = 1536L * 1024;
    private const int ResyncMinIntervalMs = 8000;
    private EngineSession? _live;
    private int _resyncing;
    private long _lastResyncAt = -100000;
    private int _deferredResync;      // a viewer resync was refused by the rate limit: run it when the window ends
    private int _deferredScheduled;
    private long _stResyncs;
    private byte[]? _stillJpeg;

    // live stream stats (guarded by _state), flushed to stream_stats.log every 5 s
    private long _stHevc, _stHevcBytes, _stSync, _stPng, _stPngBytes, _stShots;
    private long _stConfigs;
    private long _stMaxAu;
    private DateTime? _lastSyncAt;
    private bool _shotsPaused;
    private readonly HevcPreviewWorker? _preview;
    public string Model => _p.Model;

    public PhoneLink(TapSessionManager m, PairedPhone p)
    {
        _m = m; _p = p; Id = p.WireId; _address = p.LastAddress ?? "";
        _profile = PhonePerfProfile.For(_m.GetPhonePrefs(Id).Mode);
        if (HevcPreviewNative.EnsureLoaded())
        {
            _preview = new HevcPreviewWorker(Id, () => _m.RaisePreviewVideo(Id));
            _preview.SetProfile(_profile);
        }
    }

    public void ApplyPerfMode(PhonePerfMode mode)
    {
        var profile = PhonePerfProfile.For(mode);
        List<ClientSink> sinks;
        lock (_state)
        {
            _profile = profile;
            sinks = _sinks.OfType<ClientSink>().ToList();
        }
        _preview?.SetProfile(profile);
        foreach (var s in sinks) s.ApplyProfile(profile);
        StatsNote("perfMode=" + mode);
        _m.Raise();
    }

    public void SwitchTransport(string reason)
    {
        if (Interlocked.CompareExchange(ref _transportSwitch, 1, 0) != 0) return;
        EngineSession? s;
        lock (_state) s = _live;
        if (s == null) { Interlocked.Exchange(ref _transportSwitch, 0); return; }
        StatsNote("transport-switch: " + reason);
        _ = Task.Run(() => { try { s.Cancel(); } catch { } });
    }

    public bool CopyPreviewFrame(Action<byte[], int, int, int> copy) => _preview?.CopyLatest(copy) ?? false;

    public void NotifyPreviewChanged()
    {
        var prev = _preview;
        if (prev == null) return;
        bool want = _m.WantsPreview(Id);
        if (!want) { prev.Deactivate(); return; }
        bool needResync = false;
        lock (_state)
        {
            if (_hevc && (!prev.IsActive || prev.NeedsSync))
                needResync = prev.Activate(_gopValid ? _gop : null);
        }
        if (needResync) RequestPreviewKeyframe();
    }

    public void Start(CancellationToken parent)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(parent);
        var ct = _cts.Token;
        _ = Task.Run(() => ConnectLoopAsync(ct));
        _ = Task.Run(() => ScreenshotLoopAsync(ct));
        _ = Task.Run(() => StatsLoopAsync(ct));
        _ = Task.Run(() => StallLoopAsync(ct));
    }

    public void Stop()
    {
        try { _cts?.Cancel(); } catch { }
        _preview?.Dispose();
        Broadcast(Itb3.Status, Json(StatusMessage("offline", Loc.T("DetailStoppedFromPc"))), false);
    }

    private void Set(PhoneState s, string detail)
    {
        bool changed;
        lock (_state) { changed = State != s || _detail != detail; State = s; _detail = detail; }
        if (!changed) return;
        Broadcast(Itb3.Status, Json(StatusMessage()), false);
        _m.Raise();
    }

    public PhoneInfo Info(int index)
    {
        var prefs = _m.GetPhonePrefs(Id);
        lock (_state)
        {
            bool connected = State is PhoneState.Streaming or PhoneState.Preview;
            bool isUsb = _activeTarget?.Usb ?? (_m.Target(Id)?.Usb ?? false);
            return new PhoneInfo(Id, index, _p.Name, _p.Model, State, _detail, _address, _w, _h, Itb3.OrientationName(_orientation), _hevc, true, _lastFrameAt, _p.OsVersion,
                IsUsb: isUsb, IsConnected: connected, TransportPref: prefs.Transport, PerfMode: prefs.Mode);
        }
    }

    public Itb3.StatusMessage StatusMessage(string? forceState = null, string? message = null)
    {
        lock (_state)
        {
            string st = forceState ?? State switch
            {
                PhoneState.Streaming => "streaming",
                PhoneState.Preview => "preview",
                PhoneState.Offline or PhoneState.OverLimit => "offline",
                _ => "connecting",
            };
            return new Itb3.StatusMessage
            {
                DeviceId = Id, State = st, Width = _w, Height = _h, Orientation = Itb3.OrientationName(_orientation),
                Codec = _hevc ? "hevc" : "png", Message = message ?? (State is PhoneState.Failed or PhoneState.Searching or PhoneState.Connecting ? _detail : null),
            };
        }
    }

    private static byte[] Json<T>(T v) => System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(v, Itb3.Json);

    // ---------------- subscribers ----------------
    public IDisposable Subscribe(IFrameSink sink)
    {
        bool needResync = false;
        lock (_state)
        {
            if (sink is ClientSink cs) cs.ApplyProfile(_profile);
            ReplayLocked(sink, includeStill: true);
            _sinks.Add(sink);
            if (_hevc)
            {
                if (!_gopValid) needResync = true;
                else return new Unsub(this, sink);
            }
        }
        if (needResync) Resync("new viewer, no cached IDR");
        else KickScreenshot();
        return new Unsub(this, sink);
    }

    private sealed class Unsub : IDisposable
    {
        private PhoneLink? _l; private readonly IFrameSink _s;
        public Unsub(PhoneLink l, IFrameSink s) { _l = l; _s = s; }
        public void Dispose() { var l = Interlocked.Exchange(ref _l, null); if (l != null) lock (l._state) l._sinks.Remove(_s); }
    }

    public void Replay(IFrameSink sink, bool includeStill)
    {
        bool hevc, valid;
        lock (_state) { ReplayLocked(sink, includeStill); hevc = _hevc; valid = _gopValid; }
        if (!hevc) KickScreenshot();
        else if (!valid) Resync("keyframe request, no cached IDR");
    }

    private void ReplayLocked(IFrameSink sink, bool includeStill)
    {
        sink.Post(Itb3.Status, Json(StatusMessage()), false);
        // A live HEVC viewer never gets the PNG (2.3 MB on Tori = seconds on LTE); without HEVC it gets a compact JPEG.
        if (includeStill && !_hevc && (_stillJpeg ?? _still) is byte[] st) sink.Post(Itb3.StillFrame, st, false);
        if (_hevc && _gopValid)
            for (int i = 0; i < _gop.Count; i++) sink.Post(Itb3.HevcAccessUnit, _gop[i], i == 0);
    }

    private void Broadcast(byte type, byte[] payload, bool sync)
    {
        lock (_state)
            foreach (var s in _sinks) { try { s.Post(type, payload, sync); } catch { } }
    }

    private bool HasSinks { get { lock (_state) return _sinks.Count > 0; } }

    public void KickScreenshot() { try { _shotKick.Release(); } catch (SemaphoreFullException) { } }

    // ---------------- live control ----------------
    private async Task ConnectLoopAsync(CancellationToken ct)
    {
        int backoff = _profile.ReconnectInitialBackoffMs;
        while (!ct.IsCancellationRequested)
        {
            var t = _m.Target(Id);
            if (t == null)
            {
                lock (_state) _activeTarget = null;
                var pref = _m.GetPhonePrefs(Id).Transport;
                string waitMsg = pref switch
                {
                    PhoneTransportPref.UsbOnly => AppleUsbNet.Find().Count == 0 ? Loc.T("DetailUsbNoNetwork") : Loc.T("DetailWaitingUsb"),
                    PhoneTransportPref.WifiOnly => Loc.T("DetailWaitingWifi"),
                    _ => Loc.T("DetailSearchingHint"),
                };
                Set(PhoneState.Searching, waitMsg);
                if (!await Delay(1500, ct)) return;
                continue;
            }
            lock (_state) { _address = t.Display; _activeTarget = t; }
            if (!TapEngineNative.Has(RequiredLiveControl))
            {
                Set(PhoneState.Preview, Loc.T("DetailPreviewOnly"));
                if (!await Delay(10000, ct)) return;
                continue;
            }
            Set(PhoneState.Connecting, Loc.F("DetailConnectingVia", t.Display));
            EngineSession? s = null;
            var reached = new System.Runtime.CompilerServices.StrongBox<bool>(false);
            try
            {
                s = CreateControl(t, reached);
                lock (_state) { _live = s; _syncSeenThisSession = false; _lastHevcTick = Environment.TickCount64; }
                s.Start();
            }
            catch (Exception ex)
            {
                lock (_state) _live = null;
                s?.Dispose();
                lock (_state) _activeTarget = null;
                Set(PhoneState.Failed, Loc.F("DetailConnectFailed", ex.Message));
                if (!await Delay(backoff, ct)) return;
                backoff = Math.Min(backoff * 2, _profile.ReconnectMaxBackoffMs);
                continue;
            }
            string? result;
            using (ct.Register(() => Task.Run(() => s.Cancel())))
                result = await s.Ended.Task.ConfigureAwait(false);
            lock (_state) { Control = null; _live = null; _activeTarget = null; _hevc = false; _gop.Clear(); _gopBytes = 0; _gopValid = false; }
            _preview?.NotifyDiscontinuity();
            await Task.Run(() => s.Dispose());
            if (ct.IsCancellationRequested) return;
            if (Interlocked.Exchange(ref _transportSwitch, 0) == 1)
            {
                Set(PhoneState.Connecting, Loc.T("DetailSwitchingTransport"));
                backoff = _profile.ReconnectInitialBackoffMs;
                continue;
            }
            if (Interlocked.Exchange(ref _resyncing, 0) == 1)
            {
                // intentional restart for a fresh IDR: reconnect at once, keep viewers' last picture
                Set(PhoneState.Connecting, Loc.T("DetailReceivingFrame"));
                backoff = _profile.ReconnectInitialBackoffMs;
                continue;
            }
            if (reached.Value) backoff = _profile.ReconnectInitialBackoffMs;
            Set(_still != null && State == PhoneState.Preview ? PhoneState.Preview : PhoneState.Failed,
                Loc.F("DetailReconnecting", EngineException.Friendly(result)));
            if (!await Delay(backoff, ct)) return;
            backoff = Math.Min(backoff * 2, _profile.ReconnectMaxBackoffMs);
        }
    }

    /// <summary>
    /// Preview lost sync. Restart only if this session already produced an IDR and later lost it.
    /// A session that has not delivered its startup IDR yet is left alone: cancelling it restarts the stream,
    /// which again has no IDR, and the preview asks again — the reconnect/shake loop seen when keyboard taps stall video.
    /// </summary>
    private void RequestPreviewKeyframe()
    {
        lock (_state)
        {
            if (!_syncSeenThisSession) return;
            if (State != PhoneState.Streaming) return;
        }
        Resync("pc preview needs keyframe");
    }

    /// <summary>Restarts the live stream to get a fresh IDR (the only way this engine yields one). Rate-limited; safe from any thread.</summary>
    public void Resync(string reason) => Resync(reason, deferred: false);

    /// <summary>User asked to reconnect this phone. Restarts the live session if one is open; otherwise wakes the connect loop. Pairing is kept.</summary>
    public void ReconnectNow()
    {
        EngineSession? live;
        lock (_state) live = _live;
        if (live != null) Resync("manual reconnect");
        else StatsNote("manual reconnect: no live session, connect loop will retry");
    }

    private void Resync(string reason, bool deferred)
    {
        var now = Environment.TickCount64;
        long since = now - Interlocked.Read(ref _lastResyncAt);
        int minResyncMs = reason.StartsWith("manual reconnect", StringComparison.Ordinal) ? 0 : _profile.ResyncMinIntervalMs;
        if (since < minResyncMs)
        {
            // Rate-limited. A viewer waiting for an IDR must not be forgotten: retry once the window ends.
            if (!deferred && IsViewerResync(reason)) DeferResync(minResyncMs - since);
            return;
        }
        if (Interlocked.CompareExchange(ref _resyncing, 1, 0) != 0) return;
        EngineSession? s;
        lock (_state) { s = _live; if (s == null) { _resyncing = 0; return; } _stResyncs++; }
        Interlocked.Exchange(ref _lastResyncAt, now);
        Interlocked.Exchange(ref _deferredResync, 0);
        StatsNote("resync: " + reason);
        _ = Task.Run(() => { try { s.Cancel(); } catch { } });
    }

    /// <summary>True if some ITB3 viewer is dropping frames while it waits for an IDR.</summary>
    private bool AnyViewerWaitingForSync()
    {
        lock (_state) return _sinks.Any(s => s is ClientSink c && c.WaitingForSync);
    }

    private static bool IsViewerResync(string reason) =>
        reason.StartsWith("viewer", StringComparison.Ordinal) || reason.StartsWith("keyframe request", StringComparison.Ordinal)
        || reason.StartsWith("new viewer", StringComparison.Ordinal);

    private void DeferResync(long waitMs)
    {
        Interlocked.Exchange(ref _deferredResync, 1);
        if (Interlocked.CompareExchange(ref _deferredScheduled, 1, 0) != 0) return;
        _ = Task.Run(async () =>
        {
            try { await Task.Delay((int)Math.Max(0, waitMs) + 100).ConfigureAwait(false); }
            finally { Interlocked.Exchange(ref _deferredScheduled, 0); }
            if (Interlocked.Exchange(ref _deferredResync, 0) == 1 && AnyViewerWaitingForSync())
                Resync("viewer still waiting for IDR", deferred: true);
        });
    }

    private static async Task<bool> Delay(int ms, CancellationToken ct)
    {
        try { await Task.Delay(ms, ct); return true; } catch { return false; }
    }

    private unsafe EngineSession CreateControl(RemoteTarget t, System.Runtime.CompilerServices.StrongBox<bool> reached)
    {
        EngineSession? s = null;
        s = EngineSession.CreateRemote(_m.Controller, _p, t, OpControlStream, ev => OnControl(s!, ev, reached), ev => OnMedia(ev));
        return s;
    }

    private unsafe void OnControl(EngineSession s, DhEvent* ev, System.Runtime.CompilerServices.StrongBox<bool> reached)
    {
        switch (ev->Kind)
        {
            case EvPhaseChanged:
                if (ev->Phase != 14) Set(PhoneState.Connecting, PhaseName(ev->Phase));
                break;
            case EvRsdReady:
                if (ev->Rsd != null) _m.SaveOsVersion(Id, ev->Rsd->OperatingSystemVersion.ToUtf8());
                break;
            case EvScreenshotPng:
                PublishStill(ev->Payload.ToArray(), (int)ev->ImageWidth, (int)ev->ImageHeight);
                break;
            case EvInputReady:
                lock (_state) Control = s;
                reached.Value = true;
                Set(PhoneState.Streaming, Loc.T("StateStreaming"));
                break;
            case EvDisplayGeometry:
                if (ev->DisplayGeometry != null) Geometry(ev->DisplayGeometry->PixelWidth, ev->DisplayGeometry->PixelHeight, ev->DisplayGeometry->Orientation);
                break;
            case EvSessionFailed:
                lock (_state) Control = null;
                break;
        }
    }

    private void Geometry(uint w, uint h, uint o)
    {
        bool changed;
        lock (_state)
        {
            changed = (w > 0 && (_w != (int)w || _h != (int)h)) || _orientation != o;
            if (w > 0 && h > 0) { _w = (int)w; _h = (int)h; }
            _orientation = o;
        }
        if (changed) Broadcast(Itb3.Status, Json(StatusMessage()), false);
    }

    private unsafe void OnMedia(DhEvent* ev)
    {
        switch (ev->Kind)
        {
            case EvVideoConfiguration when ev->VideoConfiguration != null:
            {
                var c = ev->VideoConfiguration;
                bool first;
                lock (_state)
                {
                    first = !_hevc;
                    _vps = c->VideoParameterSet.ToArray(); _sps = c->SequenceParameterSet.ToArray(); _pps = c->PictureParameterSet.ToArray();
                    _revision = c->Revision; _hevc = true; _stConfigs++;
                    _gop.Clear(); _gopBytes = 0; _gopValid = false;
                }
                _preview?.NotifyDiscontinuity();
                Geometry(c->PixelWidth, c->PixelHeight, c->Orientation);
                if (first) Broadcast(Itb3.Status, Json(StatusMessage()), false);
                break;
            }
            case EvVideoAccessUnit when ev->VideoAccessUnit != null:
            {
                var au = ev->VideoAccessUnit;
                bool sync = au->IsSync != 0;
                bool wantPreview = _preview != null && _m.WantsPreview(Id);
                bool needPreviewResync = false;
                byte[]? annexB;
                lock (_state)
                {
                    if (!_hevc || _vps == null || _sps == null || _pps == null) return;
                    if (au->ParameterSetRevision != _revision) { _gopValid = false; if (!sync) return; }
                    var span = new ReadOnlySpan<byte>(au->Bytes.Data, checked((int)au->Bytes.Count));
                    annexB = Itb3.LengthPrefixedToAnnexB(span, sync ? new[] { _vps, _sps, _pps } : null);
                    if (annexB == null) return;
                    if (sync) { _gop.Clear(); _gopBytes = 0; _gopValid = true; }
                    if (_gopValid)
                    {
                        _gop.Add(annexB); _gopBytes += annexB.Length;
                        if (_gop.Count > GopMaxFrames || _gopBytes > GopMaxBytes) { _gop.Clear(); _gopBytes = 0; _gopValid = false; }
                    }
                    _lastFrameAt = DateTime.Now;
                    _lastHevcTick = Environment.TickCount64;
                    _stallWatch.NoteFrame();
                    _stHevc++; _stHevcBytes += annexB.Length; if (annexB.Length > _stMaxAu) _stMaxAu = annexB.Length;
                    if (sync) { _stSync++; _lastSyncAt = DateTime.Now; _syncSeenThisSession = true; }
                    foreach (var s in _sinks) { try { s.Post(Itb3.HevcAccessUnit, annexB, sync); } catch { } }
                    if (_preview != null)
                    {
                        if (wantPreview)
                        {
                            if (!_preview.IsActive || (_preview.NeedsSync && !sync))
                                needPreviewResync = _preview.Activate(_gopValid ? _gop : null);
                            else
                                _preview.Enqueue(annexB, sync);
                        }
                        else if (_preview.IsActive)
                        {
                            _preview.Deactivate();
                        }
                    }
                }
                if (needPreviewResync) RequestPreviewKeyframe();
                var g = au->Geometry;
                if (g.PixelWidth > 0) Geometry(g.PixelWidth, g.PixelHeight, g.Orientation);
                break;
            }
            case EvVideoDiscontinuity:
                lock (_state) { _gop.Clear(); _gopBytes = 0; _gopValid = false; }
                _preview?.NotifyDiscontinuity();
                break;
        }
    }

    private static string PhaseName(uint phase) => phase switch
    {
        5 => Loc.T("DetailStageAuth"),
        6 => Loc.T("DetailStageTunnel"),
        7 => Loc.T("DetailStageService"),
        8 => Loc.T("DetailStageFirstFrame"),
        9 => Loc.T("DetailStageReady"),
        10 => Loc.T("DetailStageDdi"),
        11 => Loc.T("DetailStageStream"),
        12 => Loc.T("DetailStageVideo"),
        13 => Loc.T("DetailStageInput"),
        14 => Loc.T("StateStreaming"),
        _ => Loc.T("StateConnecting"),
    };

    // ---------------- screenshots (PC preview + PNG fallback for ITB3) ----------------
    private void PublishStill(byte[] png, int w, int h)
    {
        if (png.Length == 0) return;
        bool hevc;
        lock (_state)
        {
            _still = png;
            _stillJpeg = null;
            _lastFrameAt = DateTime.Now;
            _stPng++; _stPngBytes += png.Length;
            if (w > 0 && h > 0 && !_hevc) { _w = w; _h = h; }
            hevc = _hevc;
        }
        if (!hevc && HasSinks)
        {
            var jpg = CompactJpeg(png, _profile.JpegMaxWidth, _profile.JpegQuality);
            lock (_state) if (ReferenceEquals(_still, png)) _stillJpeg = jpg;
            Broadcast(Itb3.StillFrame, jpg ?? png, false);
        }
        if (State == PhoneState.Failed) Set(PhoneState.Preview, Loc.T("DetailPreviewRetry"));
        _m.RaisePreview(Id, png);
    }

    private async Task ScreenshotLoopAsync(CancellationToken ct)
    {
        int fails = 0;
        while (!ct.IsCancellationRequested)
        {
            bool hevc, sinks;
            lock (_state) { hevc = _hevc; sinks = _sinks.Count > 0; }
            // While a main iPhone watches the live HEVC stream, every OpScreenshot opens a second RSD tunnel + screenshot
            // service on the sub-iPhone (~1/s), which competes with the encoder and Wi-Fi: pause the PC preview instead.
            bool hasHevcPreview = hevc && _preview != null;
            bool paused = hasHevcPreview || (hevc && sinks) || State is not (PhoneState.Streaming or PhoneState.Preview) || Volatile.Read(ref _resyncing) == 1 || Environment.TickCount64 - Interlocked.Read(ref _lastResyncAt) < 15000;
            lock (_state) _shotsPaused = paused;
            bool want = !hasHevcPreview && ((_m.WantsPreview(Id) && !paused) || (sinks && !hevc));
            var t = _m.Target(Id);
            if (!want || t == null || !TapEngineNative.Has(RequiredScreenshot))
            {
                await WaitKickAsync(1000, ct);
                continue;
            }
            var started = Environment.TickCount64;
            byte[]? png = null;
            try { png = await CaptureAsync(t, ct); } catch { }
            if (ct.IsCancellationRequested) return;
            if (png != null) { fails = 0; }
            else fails++;
            int intervalMs = _profile.ScreenshotIntervalMs;
            int wait = png != null ? Math.Max(100, intervalMs - (int)(Environment.TickCount64 - started)) : Math.Min(1000 << Math.Min(fails, 4), 10000);
            await WaitKickAsync(wait, ct);
        }
    }

    private async Task WaitKickAsync(int ms, CancellationToken ct)
    {
        try { await _shotKick.WaitAsync(ms, ct); } catch { }
    }

    private sealed class Shot { public byte[]? Png; public int W, H; }

    private unsafe EngineSession CreateShot(RemoteTarget t, Shot r) => EngineSession.CreateRemote(_m.Controller, _p, t, OpScreenshot, ev =>
    {
        if (ev->Kind == EvScreenshotPng) { r.Png = ev->Payload.ToArray(); r.W = (int)ev->ImageWidth; r.H = (int)ev->ImageHeight; }
    }, null);

    private async Task<byte[]?> CaptureAsync(RemoteTarget t, CancellationToken ct)
    {
        var r = new Shot();
        EngineSession s = CreateShot(t, r);
        try
        {
            s.Start();
            var done = await Task.WhenAny(s.Ended.Task, Task.Delay(15000, ct)).ConfigureAwait(false);
            if (done != s.Ended.Task) s.Cancel();
        }
        catch { }
        finally { await Task.Run(() => s.Dispose()).ConfigureAwait(false); }
        if (r.Png != null) PublishStill(r.Png, r.W, r.H);
        lock (_state) _stShots++;
        return r.Png;
    }

    /// <summary>PNG fallback for viewers: ~720 px wide JPEG q60 (tens of KB instead of ~2.3 MB).</summary>
    internal static byte[]? CompactJpeg(byte[] png, int maxWidth = 720, int quality = 60)
    {
        try
        {
            using var ms = new System.IO.MemoryStream(png);
            var dec = System.Windows.Media.Imaging.BitmapDecoder.Create(ms, System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            System.Windows.Media.Imaging.BitmapSource src = dec.Frames[0];
            double scale = Math.Min(1.0, (double)Math.Max(320, maxWidth) / Math.Max(1, Math.Min(src.PixelWidth, src.PixelHeight)));
            if (scale < 1.0) src = new System.Windows.Media.Imaging.TransformedBitmap(src, new System.Windows.Media.ScaleTransform(scale, scale));
            var enc = new System.Windows.Media.Imaging.JpegBitmapEncoder { QualityLevel = Math.Clamp(quality, 30, 95) };
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(src));
            using var o = new System.IO.MemoryStream();
            enc.Save(o);
            return o.ToArray();
        }
        catch { return null; }
    }

    // ---------------- stats ----------------
    internal void LogInput(string text) => StatsNote("input: " + text);

    /// <summary>Restarts the live session when input cannot be delivered although the phone looks connected.</summary>
    internal void RecoverControl(string reason) => Resync("control recovery: " + reason);

    private void StatsNote(string text)
    {
        try { lock (LogLock) System.IO.File.AppendAllText(StatsPath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} phone={_p.Name} {text}{Environment.NewLine}"); } catch { }
    }
    internal static readonly object LogLock = new();
    public static string StatsPath => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iToriBridge", "stream_stats.log");

    private async Task StallLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            if (!await Delay(1000, ct)) return;
            try
            {
                bool streaming, hevc;
                long last;
                lock (_state) { streaming = State == PhoneState.Streaming; hevc = _hevc; last = _lastHevcTick; }
                if (last == 0) continue;
                if (_stallWatch.ShouldRecover(Environment.TickCount64, last, streaming, hevc, _profile.ResyncMinIntervalMs))
                    Resync("video stall recovery");
            }
            catch { }
        }
    }

    private async Task StatsLoopAsync(CancellationToken ct)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        long lastSent = 0, lastDrop = 0;
        while (!ct.IsCancellationRequested)
        {
            if (!await Delay(5000, ct)) return;
            try
            {
                var trigger = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(StatsPath)!, "resync.now");
                if (System.IO.File.Exists(trigger)) { System.IO.File.Delete(trigger); Resync("diagnostic trigger"); }
            }
            catch { }
            double sec = Math.Max(0.001, sw.Elapsed.TotalSeconds);
            sw.Restart();
            var (pcFrames, pcDecodeMs) = _preview?.TakeStats() ?? (0, 0);
            string line;
            lock (_state)
            {
                long sent = 0, drop = 0, sentBytes = 0; int q = 0;
                foreach (var s in _sinks) if (s is ClientSink c) { sent += c.SentFrames; drop += c.Dropped; sentBytes += c.SentBytes; q = Math.Max(q, c.QueuedHevc); }
                long dSent = Math.Max(0, sent - lastSent), dDrop = Math.Max(0, drop - lastDrop);
                lastSent = sent; lastDrop = drop;
                var idrAgo = _lastSyncAt is DateTime t ? (DateTime.Now - t).TotalSeconds.ToString("0.0") : "-";
                line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} phone={_p.Name} state={State} hevc={_hevc} videoConfigSeen={_stConfigs} " +
                       $"hevcFps={_stHevc / sec:0.0} avgFrameBytes={(_stHevc > 0 ? _stHevcBytes / _stHevc : 0)} maxFrameBytes={_stMaxAu} kbps={_stHevcBytes * 8 / 1000 / sec:0} " +
                       $"idr={_stSync} lastIdrAgoS={idrAgo} gopFrames={_gop.Count} gopKB={_gopBytes / 1024} " +
                       $"orient={_orientation}:{Itb3.OrientationName(_orientation)} size={_w}x{_h} " +
                       $"pcPreviewFps={pcFrames / sec:0.0} pcDecodeMs={(pcFrames > 0 ? pcDecodeMs / pcFrames : 0):0.0} " +
                       $"pngFps={_stPng / sec:0.00} avgPngBytes={(_stPng > 0 ? _stPngBytes / _stPng : 0)} shots={_stShots} shotsPaused={_shotsPaused} resyncs={_stResyncs} " +
                       $"itb3Clients={_sinks.Count} sentFps={dSent / sec:0.0} sentMB={sentBytes / 1048576.0:0.0} droppedFrames={dDrop} queuedFrames={q}";
                _stHevc = _stHevcBytes = _stSync = _stPng = _stPngBytes = _stShots = _stMaxAu = 0;
            }
            try
            {
                lock (LogLock)
                {
                    var fi = new System.IO.FileInfo(StatsPath);
                    if (fi.Exists && fi.Length > 2 * 1024 * 1024) System.IO.File.Delete(StatsPath);
                    System.IO.File.AppendAllText(StatsPath, line + Environment.NewLine);
                }
            }
            catch { }
        }
    }
}
