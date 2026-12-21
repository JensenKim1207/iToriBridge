using System.Collections.Concurrent;
using System.IO;
using System.Net.Sockets;
using System.Text.Json;

namespace IToriBridge.Core;

/// <summary>
/// Connects to another active PC's iToriBridge server over the existing ITB3 TCP protocol (Viewer Mode).
/// Never calls POST /api/bridges, so it never overwrites or kicks the Main PC's session even on a 1-device account.
/// </summary>
public sealed class RemoteBridgeClient : IDisposable
{
    private readonly object _lock = new();
    private readonly Dictionary<string, RemoteDeviceSession> _sessions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _previewTargets = new(StringComparer.Ordinal);
    private RemoteBridgeInfo? _bridge;
    private string? _token;
    private int _maxDevices = 10;
    private bool _previewEnabled = true;
    private CancellationTokenSource? _cts;
    private bool _disposed;

    public event Action? Changed;
    /// <summary>(deviceId, PNG/JPEG bytes) for still-frame fallback. Raised on a worker thread.</summary>
    public event Action<string, byte[]>? PreviewFrame;
    /// <summary>(deviceId) raised on a worker thread when a decoded HEVC BGRA frame is ready.</summary>
    public event Action<string>? PreviewVideoReady;

    public bool Connected { get { lock (_lock) return _cts != null && _bridge != null; } }
    public RemoteBridgeInfo? ActiveBridge { get { lock (_lock) return _bridge; } }

    public bool PreviewEnabled
    {
        get { lock (_lock) return _previewEnabled; }
        set
        {
            List<RemoteDeviceSession> list;
            lock (_lock)
            {
                if (_previewEnabled == value) return;
                _previewEnabled = value;
                list = _sessions.Values.ToList();
            }
            foreach (var s in list) s.NotifyPreviewChanged();
        }
    }

    public int MaxDevices
    {
        get { lock (_lock) return _maxDevices; }
        set { lock (_lock) _maxDevices = Math.Clamp(value, 1, 10); }
    }

    public void Connect(RemoteBridgeInfo bridge, string token, int maxDevices = 10)
    {
        Disconnect();
        lock (_lock)
        {
            if (_disposed) return;
            _bridge = bridge;
            _token = token;
            _maxDevices = Math.Clamp(maxDevices, 1, 10);
            _cts = new CancellationTokenSource();
            SyncDevicesLocked(bridge, _cts.Token);
        }
        Changed?.Invoke();
    }

    /// <summary>Updates the remote device list from a fresh GET /api/bridges response without dropping existing streams.</summary>
    public void UpdateBridge(RemoteBridgeInfo bridge)
    {
        bool changed = false;
        lock (_lock)
        {
            if (_cts == null || _bridge == null) return;
            if (!string.Equals(_bridge.BridgeId, bridge.BridgeId, StringComparison.OrdinalIgnoreCase)) return;
            _bridge = bridge;
            changed = SyncDevicesLocked(bridge, _cts.Token);
        }
        if (changed) Changed?.Invoke();
    }

    private bool SyncDevicesLocked(RemoteBridgeInfo bridge, CancellationToken ct)
    {
        bool changed = false;
        var incoming = (bridge.Devices ?? new List<RemoteBridgeDevice>())
            .Where(d => !string.IsNullOrWhiteSpace(d.DeviceId))
            .ToList();
        var incomingIds = new HashSet<string>(incoming.Select(d => d.DeviceId), StringComparer.Ordinal);

        foreach (var gone in _sessions.Keys.Where(id => !incomingIds.Contains(id)).ToList())
        {
            _sessions[gone].Dispose();
            _sessions.Remove(gone);
            changed = true;
        }

        for (int i = 0; i < incoming.Count; i++)
        {
            var dev = incoming[i];
            if (_sessions.TryGetValue(dev.DeviceId, out var existing))
            {
                existing.UpdateMeta(i + 1, dev, bridge.Host, bridge.Port);
            }
            else
            {
                var sess = new RemoteDeviceSession(this, i + 1, dev, bridge.Host, bridge.Port, _token ?? "", ct);
                _sessions[dev.DeviceId] = sess;
                sess.Start();
                changed = true;
            }
        }
        return changed;
    }

    public void Disconnect()
    {
        List<RemoteDeviceSession> toDispose;
        CancellationTokenSource? cts;
        lock (_lock)
        {
            cts = _cts;
            _cts = null;
            _bridge = null;
            toDispose = _sessions.Values.ToList();
            _sessions.Clear();
        }
        try { cts?.Cancel(); } catch { }
        foreach (var s in toDispose) { try { s.Dispose(); } catch { } }
        try { cts?.Dispose(); } catch { }
        Changed?.Invoke();
    }

    public void SetPreviewTargets(IEnumerable<string> ids)
    {
        List<RemoteDeviceSession> list;
        lock (_lock)
        {
            _previewTargets.Clear();
            foreach (var id in ids) if (!string.IsNullOrWhiteSpace(id)) _previewTargets.Add(id);
            list = _sessions.Values.ToList();
        }
        foreach (var s in list) s.NotifyPreviewChanged();
    }

    internal bool WantsPreview(string id)
    {
        lock (_lock) return _previewEnabled && _previewTargets.Contains(id);
    }

    internal void RaiseChanged() => Changed?.Invoke();
    internal void RaisePreviewFrame(string id, byte[] data) => PreviewFrame?.Invoke(id, data);
    internal void RaisePreviewVideo(string id) => PreviewVideoReady?.Invoke(id);

    public List<PhoneInfo> Snapshot()
    {
        lock (_lock)
        {
            int max = _maxDevices;
            return _sessions.Values
                .OrderBy(s => s.Index)
                .Select((s, idx) => s.ToInfo(idx + 1, idx < max))
                .ToList();
        }
    }

    public bool CopyPreviewFrame(string id, Action<byte[], int, int, int> copy)
    {
        RemoteDeviceSession? s;
        lock (_lock) _sessions.TryGetValue(id, out s);
        return s?.CopyPreviewFrame(copy) ?? false;
    }

    public bool SendTouch(string id, int phase, int x, int y)
    {
        RemoteDeviceSession? s;
        lock (_lock) _sessions.TryGetValue(id, out s);
        return s?.EnqueueCommand(Itb3.EncodeJsonFrame(Itb3.Touch, new Itb3.TouchCommand { Phase = phase, X = x, Y = y, Id = 1 })) ?? false;
    }

    public bool SendHardwareButton(string id, string button)
    {
        RemoteDeviceSession? s;
        lock (_lock) _sessions.TryGetValue(id, out s);
        return s?.EnqueueCommand(Itb3.EncodeJsonFrame(Itb3.Button, new Itb3.ButtonCommand { Button = button })) ?? false;
    }

    public bool SendKeyboard(string id, string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        RemoteDeviceSession? s;
        lock (_lock) _sessions.TryGetValue(id, out s);
        return s?.EnqueueCommand(Itb3.EncodeJsonFrame(Itb3.Keyboard, new Itb3.KeyboardCommand { Text = text })) ?? false;
    }

    public bool SendKeyUsage(string id, ushort usage, byte mods)
    {
        if (usage == 0) return false;
        RemoteDeviceSession? s;
        lock (_lock) _sessions.TryGetValue(id, out s);
        return s?.EnqueueCommand(Itb3.EncodeJsonFrame(Itb3.Keyboard, new Itb3.KeyboardCommand { Usage = usage, Mods = mods })) ?? false;
    }

    public bool SendKeyPhase(string id, uint phase, ushort usage, byte mods)
    {
        if (phase != 3 && usage == 0) return false;
        RemoteDeviceSession? s;
        lock (_lock) _sessions.TryGetValue(id, out s);
        return s?.EnqueueCommand(Itb3.EncodeJsonFrame(Itb3.Keyboard, new Itb3.KeyboardCommand { Usage = usage, Mods = mods, Phase = phase })) ?? false;
    }

    public bool SendWheel(string id, int delta, int rotationDegrees)
    {
        if (delta == 0) return false;
        RemoteDeviceSession? s;
        lock (_lock) _sessions.TryGetValue(id, out s);
        if (s == null) return false;
        s.SendWheel(delta, rotationDegrees);
        return true;
    }

    public void Dispose()
    {
        _disposed = true;
        Disconnect();
    }

    /// <summary>One ITB3 TCP stream connection to a single sub-iPhone hosted on the Main PC.</summary>
    private sealed class RemoteDeviceSession : IDisposable
    {
        private readonly RemoteBridgeClient _owner;
        private readonly string _deviceId;
        private readonly string _token;
        private readonly CancellationTokenSource _cts;
        private readonly HevcPreviewWorker? _preview;
        private readonly object _stateLock = new();
        private readonly ConcurrentQueue<byte[]> _outbox = new();
        private readonly SemaphoreSlim _outSignal = new(0, int.MaxValue);

        public int Index { get; private set; }
        private string _name;
        private string _model;
        private string _host;
        private int _port;
        private PhoneState _state = PhoneState.Connecting;
        private string _detail = Loc.T("RemoteDetailConnecting");
        private int _width;
        private int _height;
        private string _orientation = "portrait";
        private bool _hevc;
        private DateTime? _lastFrameAt;
        private bool _disposed;

        public RemoteDeviceSession(RemoteBridgeClient owner, int index, RemoteBridgeDevice dev, string host, int port, string token, CancellationToken parentCt)
        {
            _owner = owner;
            Index = index;
            _deviceId = dev.DeviceId;
            _name = string.IsNullOrWhiteSpace(dev.Name) ? "iPhone" : dev.Name;
            _model = dev.Model ?? "";
            _host = host;
            _port = port;
            _token = token;
            _cts = CancellationTokenSource.CreateLinkedTokenSource(parentCt);
            if (HevcPreviewNative.EnsureLoaded())
                _preview = new HevcPreviewWorker(_deviceId, () => _owner.RaisePreviewVideo(_deviceId));
        }

        public void Start() => _ = Task.Run(() => RunLoopAsync(_cts.Token));

        public void UpdateMeta(int index, RemoteBridgeDevice dev, string host, int port)
        {
            lock (_stateLock)
            {
                Index = index;
                if (!string.IsNullOrWhiteSpace(dev.Name)) _name = dev.Name;
                if (!string.IsNullOrWhiteSpace(dev.Model)) _model = dev.Model;
                _host = host;
                _port = port;
            }
        }

        public PhoneInfo ToInfo(int index, bool allowed)
        {
            lock (_stateLock)
            {
                return new PhoneInfo(
                    _deviceId,
                    index,
                    _name,
                    _model,
                    allowed ? _state : PhoneState.OverLimit,
                    _detail,
                    _host + ":" + _port,
                    _width,
                    _height,
                    _orientation,
                    _hevc,
                    allowed,
                    _lastFrameAt,
                    null,
                    IsUsb: false,
                    IsConnected: _state is PhoneState.Streaming or PhoneState.Preview);
            }
        }

        public bool CopyPreviewFrame(Action<byte[], int, int, int> copy) => _preview?.CopyLatest(copy) ?? false;

        public void NotifyPreviewChanged()
        {
            if (_preview == null) return;
            if (_owner.WantsPreview(_deviceId))
            {
                if (_preview.Activate(null))
                    EnqueueCommand(Itb3.EncodeFrame(Itb3.RequestKeyframe, ReadOnlySpan<byte>.Empty));
            }
            else
            {
                _preview.Deactivate();
            }
        }

        private int _wheelPending;
        private int _wheelBusy;
        private int _wheelRot;

        public void SendWheel(int delta, int rotationDegrees)
        {
            Volatile.Write(ref _wheelRot, rotationDegrees);
            Interlocked.Add(ref _wheelPending, delta);
            if (Interlocked.CompareExchange(ref _wheelBusy, 1, 0) != 0) return;
            _ = Task.Run(async () =>
            {
                try
                {
                    while (!_disposed && !_cts.IsCancellationRequested)
                    {
                        int d = Interlocked.Exchange(ref _wheelPending, 0);
                        if (d == 0) break;
                        int rot = Volatile.Read(ref _wheelRot);
                        var steps = PhoneWheel.Gesture(d / 120.0, rot);
                        for (int i = 0; i < steps.Count; i++)
                        {
                            var st = steps[i];
                            EnqueueCommand(Itb3.EncodeJsonFrame(Itb3.Touch, new Itb3.TouchCommand { Phase = st.Phase, X = st.X, Y = st.Y, Id = 1 }));
                            if (i + 1 < steps.Count) await Task.Delay(12, _cts.Token).ConfigureAwait(false);
                        }
                    }
                }
                catch { }
                finally { Volatile.Write(ref _wheelBusy, 0); }
            });
        }

        public bool EnqueueCommand(byte[] frame)
        {
            if (_disposed || _cts.IsCancellationRequested) return false;
            if (_outbox.Count > 512) return false;
            _outbox.Enqueue(frame);
            try { _outSignal.Release(); } catch { }
            return true;
        }

        private void SetState(PhoneState st, string detail)
        {
            lock (_stateLock) { _state = st; _detail = detail; }
            _owner.RaiseChanged();
        }

        private async Task RunLoopAsync(CancellationToken ct)
        {
            int backoffMs = 1500;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    await ConnectOnceAsync(ct).ConfigureAwait(false);
                    backoffMs = 1500;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    SetState(PhoneState.Failed, Loc.F("RemoteDetailRetry", ex.Message));
                }

                try { await Task.Delay(backoffMs, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
                backoffMs = Math.Min(backoffMs + 1500, 6000);
            }
        }

        private async Task ConnectOnceAsync(CancellationToken ct)
        {
            string host;
            int port;
            lock (_stateLock) { host = _host; port = _port; }
            SetState(PhoneState.Connecting, Loc.F("RemoteDetailDial", host, port));

            using var tcp = new TcpClient { NoDelay = true };
            using (var connCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                connCts.CancelAfter(5000);
                await tcp.ConnectAsync(host, port, connCts.Token).ConfigureAwait(false);
            }

            using var net = tcp.GetStream();
            var hello = new Itb3.Hello
            {
                Token = _token,
                DeviceId = _deviceId,
                Client = "pc/" + BridgeDefaults.AppVersion,
                Codecs = new[] { "hevc", "png" },
            };
            await net.WriteAsync(Itb3.EncodeHello(hello), ct).ConfigureAwait(false);

            (Itb3.Accept? accept, Itb3.Reject? reject) reply;
            using (var hsCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                hsCts.CancelAfter(5000);
                reply = await Itb3.ReadReplyAsync(net, hsCts.Token).ConfigureAwait(false);
            }

            if (reply.reject != null)
            {
                SetState(PhoneState.Failed, reply.reject.Message.Length > 0 ? reply.reject.Message : reply.reject.Code);
                await Task.Delay(4000, ct).ConfigureAwait(false);
                return;
            }
            if (reply.accept == null) throw new InvalidDataException(Loc.T("RemoteDetailEmptyReply"));

            var a = reply.accept;
            lock (_stateLock)
            {
                if (!string.IsNullOrWhiteSpace(a.DeviceName)) _name = a.DeviceName;
                if (a.Width > 0) _width = a.Width;
                if (a.Height > 0) _height = a.Height;
                if (!string.IsNullOrWhiteSpace(a.Orientation)) _orientation = a.Orientation!;
                _hevc = string.Equals(a.Codec, "hevc", StringComparison.OrdinalIgnoreCase);
                _state = PhoneState.Streaming;
                _detail = Loc.T("RemoteDetailControlling");
            }
            _owner.RaiseChanged();

            if (_preview != null && _owner.WantsPreview(_deviceId))
                _preview.Activate(null);

            // Drain any stale queued commands from before reconnect
            while (_outbox.TryDequeue(out _)) { }

            using var link = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var writer = WriteLoopAsync(net, link.Token);
            var pinger = PingLoopAsync(link.Token);
            try
            {
                await ReadLoopAsync(net, link.Token).ConfigureAwait(false);
            }
            finally
            {
                link.Cancel();
                _preview?.NotifyDiscontinuity();
                try { await writer.ConfigureAwait(false); } catch { }
                try { await pinger.ConfigureAwait(false); } catch { }
            }
        }

        private async Task ReadLoopAsync(NetworkStream net, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                var frame = await Itb3.ReadFrameAsync(net, fromClient: false, ct).ConfigureAwait(false);
                if (frame == null) return;
                var (type, payload) = frame.Value;
                switch (type)
                {
                    case Itb3.HevcAccessUnit:
                    {
                        bool sync = Itb3.IsHevcSyncFrame(payload);
                        lock (_stateLock)
                        {
                            _hevc = true;
                            _lastFrameAt = DateTime.Now;
                            if (_state != PhoneState.Streaming) { _state = PhoneState.Streaming; _detail = Loc.T("RemoteDetailControlling"); }
                        }
                        if (_preview != null && _owner.WantsPreview(_deviceId))
                        {
                            if (!_preview.IsActive) _preview.Activate(null);
                            _preview.Enqueue(payload, sync);
                        }
                        break;
                    }
                    case Itb3.StillFrame:
                    {
                        lock (_stateLock) _lastFrameAt = DateTime.Now;
                        if (_owner.WantsPreview(_deviceId))
                            _owner.RaisePreviewFrame(_deviceId, payload);
                        break;
                    }
                    case Itb3.Status:
                    {
                        try
                        {
                            var st = JsonSerializer.Deserialize<Itb3.StatusMessage>(payload, Itb3.Json);
                            if (st != null)
                            {
                                lock (_stateLock)
                                {
                                    if (st.Width > 0) _width = st.Width;
                                    if (st.Height > 0) _height = st.Height;
                                    if (!string.IsNullOrWhiteSpace(st.Orientation)) _orientation = st.Orientation;
                                    _hevc = string.Equals(st.Codec, "hevc", StringComparison.OrdinalIgnoreCase);
                                    if (!string.IsNullOrWhiteSpace(st.Message)) _detail = st.Message!;
                                    _state = st.State switch
                                    {
                                        "streaming" => PhoneState.Streaming,
                                        "preview" => PhoneState.Preview,
                                        "connecting" => PhoneState.Connecting,
                                        "failed" => PhoneState.Failed,
                                        _ => _state,
                                    };
                                }
                                _owner.RaiseChanged();
                            }
                        }
                        catch { }
                        break;
                    }
                    case Itb3.Pong:
                        break;
                }
            }
        }

        private async Task WriteLoopAsync(NetworkStream net, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                await _outSignal.WaitAsync(ct).ConfigureAwait(false);
                while (_outbox.TryDequeue(out var pkt))
                {
                    await net.WriteAsync(pkt, ct).ConfigureAwait(false);
                }
            }
        }

        private async Task PingLoopAsync(CancellationToken ct)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(10));
            uint seq = 0;
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                var buf = new byte[4];
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(buf, ++seq);
                EnqueueCommand(Itb3.EncodeFrame(Itb3.Ping, buf));
            }
        }

        public void Dispose()
        {
            _disposed = true;
            try { _cts.Cancel(); } catch { }
            try { _preview?.Dispose(); } catch { }
            try { _cts.Dispose(); } catch { }
            try { _outSignal.Dispose(); } catch { }
        }
    }
}
