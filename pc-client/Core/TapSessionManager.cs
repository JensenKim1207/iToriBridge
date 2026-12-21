using System.Net;
using System.Net.Sockets;
using static IToriBridge.Core.TapEngineNative;

namespace IToriBridge.Core;

public enum PhoneState { Offline, Searching, Connecting, Streaming, Preview, OverLimit, Failed }

/// <summary>UI / API snapshot of one paired sub-iPhone.</summary>
public sealed record PhoneInfo(string Id, int Index, string Name, string Model, PhoneState State, string Detail, string Address,
    int Width, int Height, string Orientation, bool Hevc, bool Allowed, DateTime? LastFrameAt, string? OsVersion,
    bool IsUsb = false, bool IsConnected = false, PhoneTransportPref TransportPref = PhoneTransportPref.AutoUsbFirst, PhonePerfMode PerfMode = PhonePerfMode.Performance);

/// <summary>Receives frames for one device. Post must never block (it runs on the engine's media thread).</summary>
public interface IFrameSink
{
    void Post(byte type, byte[] payload, bool hevcSync);
}

/// <summary>
/// Owns every sub-iPhone connection (1..maxDevices at once): Pairable Host pairing, mDNS discovery + auth-tag matching,
/// one live-control session per phone (HEVC access units + touch/buttons/keyboard/rotation), PNG screenshots for the PC preview,
/// and fan-out of frames to ITB3 stream clients.
/// </summary>
public sealed class TapSessionManager : IDisposable
{
    public const int HardMaxDevices = 10;
    private readonly object _lock = new();
    private readonly Dictionary<string, PhoneLink> _links = new(StringComparer.Ordinal);
    private PairingStoreData _store;
    private CancellationTokenSource? _cts;
    private int _maxDevices = 1;
    private Dictionary<string, RemoteTarget> _found = new(StringComparer.Ordinal);
    private readonly Dictionary<string, PhoneDevicePrefs> _prefs = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _supervisorWake = new(0, 1);
    private volatile bool _forceDiscovery;
    private DateTime _lastDiscovery = DateTime.MinValue;

    public event Action? Changed;
    /// <summary>(device id, PNG bytes) for the PC preview fallback. Raised on a worker thread.</summary>
    public event Action<string, byte[]>? PreviewFrame;
    /// <summary>(device id) raised on a worker thread when a decoded HEVC BGRA frame is ready.</summary>
    public event Action<string>? PreviewVideoReady;
    public event Action<string>? PairingCode;
    /// <summary>(message, done: null = in progress, true = paired, false = failed/cancelled).</summary>
    public event Action<string, bool?>? PairingStatus;

    public bool Running => _cts != null;
    public string Model { get; set; } = "Mac17,7";
    public string PcName { get; set; } = Environment.MachineName;
    private bool _previewEnabled = true;
    public bool PreviewEnabled
    {
        get { lock (_lock) return _previewEnabled; }
        set
        {
            List<PhoneLink>? notify = null;
            lock (_lock)
            {
                if (_previewEnabled == value) return;
                _previewEnabled = value;
                notify = _links.Values.ToList();
            }
            if (notify != null) foreach (var l in notify) l.NotifyPreviewChanged();
        }
    }
    public int PreviewIntervalMs { get; set; } = 900;
    private HashSet<string> _previewTargets = new(StringComparer.Ordinal);

    public TapSessionManager()
    {
        _store = new PairingStoreData();
        try { _store = PairingStore.Load(); } catch { }
    }

    public static bool EngineReady => TapEngineNative.EnsureLoaded();
    public static string EngineError => TapEngineNative.LoadError ?? "";

    public int MaxDevices
    {
        get => _maxDevices;
        set { int v = Math.Clamp(value, 1, HardMaxDevices); if (v == _maxDevices) return; _maxDevices = v; Raise(); }
    }

    /// <summary>Which devices the PC window is showing right now (live HEVC decode runs only for these).</summary>
    public void SetPreviewTargets(IEnumerable<string> ids)
    {
        List<PhoneLink>? notify = null;
        lock (_lock)
        {
            var next = new HashSet<string>(ids, StringComparer.Ordinal);
            if (_previewTargets.SetEquals(next)) return;
            _previewTargets = next;
            notify = _links.Values.ToList();
        }
        if (notify != null) foreach (var l in notify) l.NotifyPreviewChanged();
    }

    // ================= v2.1.2 per-phone preferences =================
    public void LoadPhonePreferences(IDictionary<string, PhoneDevicePrefs>? prefs)
    {
        List<(PhoneLink Link, PhonePerfMode Mode)> apply = new();
        lock (_lock)
        {
            _prefs.Clear();
            if (prefs != null)
            {
                foreach (var (k, v) in prefs)
                    if (!string.IsNullOrEmpty(k) && v != null) _prefs[k] = v.Clone();
            }
            foreach (var (id, l) in _links)
                apply.Add((l, _prefs.TryGetValue(id, out var p) ? p.Mode : PhonePerfMode.Performance));
        }
        foreach (var (l, mode) in apply) l.ApplyPerfMode(mode);
        Raise();
    }

    public PhoneDevicePrefs GetPhonePrefs(string id)
    {
        lock (_lock)
            return _prefs.TryGetValue(id, out var p) ? p.Clone() : new PhoneDevicePrefs();
    }

    public void SetPhoneTransportPref(string id, PhoneTransportPref pref)
    {
        PhoneLink? switchLink = null;
        lock (_lock)
        {
            if (!_prefs.TryGetValue(id, out var p)) _prefs[id] = p = new PhoneDevicePrefs();
            p.Transport = pref;
            if (_found.TryGetValue(id, out var cur) && !TransportSelection.MatchesPreference(cur.Usb, pref))
                _found.Remove(id);
            if (_links.TryGetValue(id, out var l) && l.HasActiveSession && !TransportSelection.MatchesPreference(l.ActiveIsUsb, pref))
                switchLink = l;
        }
        _forceDiscovery = true;
        try { _supervisorWake.Release(); } catch (SemaphoreFullException) { }
        switchLink?.SwitchTransport("transport preference changed to " + pref);
        Raise();
    }

    public void SetPhonePerfMode(string id, PhonePerfMode mode)
    {
        PhoneLink? link;
        lock (_lock)
        {
            if (!_prefs.TryGetValue(id, out var p)) _prefs[id] = p = new PhoneDevicePrefs();
            p.Mode = mode;
            _links.TryGetValue(id, out link);
        }
        link?.ApplyPerfMode(mode);
        Raise();
    }

    // ================= devices =================
    public List<PairedPhone> PairedPhones() { lock (_lock) return _store.Phones.Where(p => p.Committed).OrderBy(p => p.PairedAt).ToList(); }

    public bool IsAllowed(string id)
    {
        var list = PairedPhones();
        int i = list.FindIndex(p => p.WireId == id);
        return i >= 0 && i < _maxDevices;
    }

    public PairedPhone? Find(string id) => PairedPhones().FirstOrDefault(p => p.WireId == id);

    public List<PhoneInfo> Snapshot()
    {
        var list = PairedPhones();
        var o = new List<PhoneInfo>();
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            bool allowed = i < _maxDevices;
            PhoneLink? l;
            lock (_lock) _links.TryGetValue(p.WireId, out l);
            var pref = GetPhonePrefs(p.WireId);
            if (!allowed) { o.Add(new PhoneInfo(p.WireId, i + 1, p.Name, p.Model, PhoneState.OverLimit, Loc.T("StateOverLimit"), p.LastAddress ?? "", 0, 0, "unknown", false, false, null, p.OsVersion, false, false, pref.Transport, pref.Mode)); continue; }
            if (l == null || !Running) { o.Add(new PhoneInfo(p.WireId, i + 1, p.Name, p.Model, PhoneState.Offline, Running ? Loc.T("StateWaiting") : Loc.T("BridgeStopped"), p.LastAddress ?? "", 0, 0, "unknown", false, true, null, p.OsVersion, false, false, pref.Transport, pref.Mode)); continue; }
            o.Add(l.Info(i + 1));
        }
        return o;
    }

    public bool Unpair(string id)
    {
        PhoneLink? l;
        lock (_lock)
        {
            int n = _store.Phones.RemoveAll(p => p.WireId == id);
            if (n == 0) return false;
            PairingStore.Save(_store);
            _links.Remove(id, out l);
        }
        l?.Stop();
        Raise();
        return true;
    }

    public void Rename(string id, string name)
    {
        lock (_lock)
        {
            var p = _store.Phones.FirstOrDefault(x => x.WireId == id);
            if (p == null) return;
            p.Name = name.Trim().Length > 0 ? name.Trim() : p.Name;
            PairingStore.Save(_store);
        }
        Raise();
    }

    // ================= lifecycle =================
    public void Start()
    {
        if (_cts != null) return;
        if (!EngineReady) throw new InvalidOperationException(Loc.F("ErrEngineLoadDll", EngineError ?? ""));
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _ = Task.Run(() => SupervisorAsync(ct));
        Raise();
    }

    public void Stop()
    {
        var c = _cts;
        _cts = null;
        c?.Cancel();
        List<PhoneLink> links;
        lock (_lock) { links = _links.Values.ToList(); _links.Clear(); }
        foreach (var l in links) l.Stop();
        Raise();
    }

    public void Dispose() { Stop(); CancelPairing(); }

    internal void Raise() { try { Changed?.Invoke(); } catch { } }
    internal void RaisePreview(string id, byte[] png) { try { PreviewFrame?.Invoke(id, png); } catch { } }
    internal void RaisePreviewVideo(string id) { try { PreviewVideoReady?.Invoke(id); } catch { } }
    internal bool WantsPreview(string id) { lock (_lock) return _previewEnabled && _previewTargets.Contains(id); }
    internal ControllerIdentityRecord Controller { get { lock (_lock) return PairingStore.EnsureController(_store); } }
    internal RemoteTarget? Target(string id) { lock (_lock) return _found.TryGetValue(id, out var t) ? t : null; }
    internal void SaveOsVersion(string id, string os)
    {
        if (os.Length == 0) return;
        lock (_lock)
        {
            var p = _store.Phones.FirstOrDefault(x => x.WireId == id);
            if (p == null || p.OsVersion == os) return;
            p.OsVersion = os;
            PairingStore.Save(_store);
        }
    }

    private async Task SupervisorAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var phones = PairedPhones();
                var allowed = phones.Take(_maxDevices).ToList();
                // Discover every 4 s while something is not connected, 6 s if a Wi-Fi phone wants AutoUsbFirst (fast Wi-Fi -> USB upgrade), 15 s otherwise.
                bool anyDown, anyWifiAuto;
                lock (_lock)
                {
                    anyDown = allowed.Any(p => !_links.TryGetValue(p.WireId, out var l) || l.State is not (PhoneState.Streaming or PhoneState.Preview));
                    anyWifiAuto = allowed.Any(p =>
                        (!_prefs.TryGetValue(p.WireId, out var pr) || pr.Transport == PhoneTransportPref.AutoUsbFirst)
                        && _links.TryGetValue(p.WireId, out var l) && l.IsConnected && !l.ActiveIsUsb);
                }
                var since = DateTime.UtcNow - _lastDiscovery;
                int intervalSec = anyDown ? 4 : (anyWifiAuto ? 6 : 15);
                bool forced = _forceDiscovery;
                if (allowed.Count > 0 && (forced || since > TimeSpan.FromSeconds(intervalSec)))
                {
                    _forceDiscovery = false;
                    await DiscoverAsync(allowed, ct);
                    _lastDiscovery = DateTime.UtcNow;
                }
                lock (_lock)
                {
                    foreach (var p in allowed)
                        if (!_links.ContainsKey(p.WireId)) { var l = new PhoneLink(this, p); _links[p.WireId] = l; l.Start(ct); }
                    foreach (var id in _links.Keys.Where(k => !allowed.Any(p => p.WireId == k)).ToList())
                    { _links.Remove(id, out var gone); gone?.Stop(); }
                }
                Raise();
            }
            catch (OperationCanceledException) { return; }
            catch { }
            try { await _supervisorWake.WaitAsync(1000, ct); } catch { return; }
        }
    }

    private async Task DiscoverAsync(List<PairedPhone> phones, CancellationToken ct)
    {
        var nics = AppleUsbNet.Find().Concat(AppleUsbNet.Lan()).ToList();
        if (nics.Count == 0) return;
        var services = await Mdns.BrowseAsync(nics, 1200, ct);
        var found = new Dictionary<string, RemoteTarget>(StringComparer.Ordinal);
        bool dirty = false;
        foreach (var p in phones)
        {
            var irk = p.IrkBytes;
            if (irk.Length != 16) continue;
            var pref = GetPhonePrefs(p.WireId).Transport;
            var candidates = new List<(MdnsService Svc, List<byte[]> Tags, byte[] Want, IPAddress Addr)>();
            foreach (var s in services)
            {
                var tags = AuthTag.Decode(s.AuthTags);
                var want = AuthTag.Compute(irk, s.Identifier);
                if (!tags.Any(t => t.AsSpan().SequenceEqual(want))) continue;
                var addr = s.Addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
                           ?? s.Addresses.FirstOrDefault(a => a.IsIPv6LinkLocal && a.ScopeId != 0)
                           ?? s.Addresses.FirstOrDefault();
                if (addr == null) continue;
                candidates.Add((s, tags, want, addr));
            }
            var chosen = TransportSelection.SelectCandidate(candidates, c => c.Svc.AppleUsb, pref);
            if (chosen.Svc == null) continue;
            var svc = chosen.Svc;
            byte Txt(string k, byte d) => svc.Txt != null && svc.Txt.TryGetValue(k, out var v) && byte.TryParse(v, out var b) ? b : d;
            var t = new RemoteTarget(svc.Identifier, chosen.Addr, svc.Port, chosen.Tags, Txt("ver", 26), Txt("minVer", 8), Txt("flags", 0), svc.AppleUsb, svc.InterfaceName);
            found[p.WireId] = t;
            lock (_lock)
            {
                var rec = _store.Phones.FirstOrDefault(x => x.WireId == p.WireId);
                if (rec != null && (rec.LastServiceIdentifier != svc.Identifier || rec.LastAddress != t.Display))
                { rec.LastServiceIdentifier = svc.Identifier; rec.AuthTag = Convert.ToBase64String(chosen.Want); rec.LastAddress = t.Display; dirty = true; }
            }
        }
        List<(PhoneLink Link, string Reason)> toSwitch = new();
        lock (_lock)
        {
            // Keep the last endpoint of a phone that is connected and still matches its transport pref (one lost mDNS packet).
            foreach (var (k, v) in _found)
            {
                var pref = _prefs.TryGetValue(k, out var pr) ? pr.Transport : PhoneTransportPref.AutoUsbFirst;
                if (!found.ContainsKey(k) && TransportSelection.MatchesPreference(v.Usb, pref)
                    && _links.TryGetValue(k, out var l) && l.State is PhoneState.Streaming or PhoneState.Preview)
                    found[k] = v;
            }
            _found = found;
            if (dirty) PairingStore.Save(_store);

            // Check if any active PhoneLink should switch transport (e.g. Wi-Fi -> USB auto-upgrade or manual switch).
            foreach (var (id, link) in _links)
            {
                if (!link.HasActiveSession) continue;
                var pref = _prefs.TryGetValue(id, out var pr) ? pr.Transport : PhoneTransportPref.AutoUsbFirst;
                bool hasNext = found.TryGetValue(id, out var nextTarget);
                if (TransportSelection.ShouldSwitch(
                    link.ActiveIsUsb, link.ActiveEndpoint,
                    hasNext, nextTarget?.Usb ?? false, nextTarget?.Display ?? "",
                    pref))
                {
                    toSwitch.Add((link, hasNext ? "switch to " + (nextTarget!.Usb ? "USB" : "Wi-Fi") : "transport preference " + pref));
                }
            }
        }
        foreach (var (link, reason) in toSwitch) link.SwitchTransport(reason);
    }

    // ================= ITB3 / UI entry points =================
    private PhoneLink? Link(string id) { lock (_lock) return _links.TryGetValue(id, out var l) ? l : null; }

    public IDisposable? Subscribe(string id, IFrameSink sink) => Link(id)?.Subscribe(sink);
    public Itb3.StatusMessage Status(string id) => Link(id)?.StatusMessage() ?? new Itb3.StatusMessage { DeviceId = id, State = "offline" };
    public void ResendKeyframe(string id, IFrameSink sink) => Link(id)?.Replay(sink, includeStill: true);
    public void RequestScreenshot(string id) => Link(id)?.KickScreenshot();
    public bool CopyPreviewFrame(string id, Action<byte[], int, int, int> copy) => Link(id)?.CopyPreviewFrame(copy) ?? false;
    public void Resync(string id, string reason) => Link(id)?.Resync(reason);
    public void ReconnectPhone(string id) => Link(id)?.ReconnectNow();

    /// <summary>
    /// fix13: a main-iPhone viewer is about to touch this phone (viewer attached, or sent a touch/tap/swipe).
    /// Removes the virtual keyboard that PC typing may have attached, so the stock on-screen keyboard appears.
    /// Skipped when no PC/keyboard input was sent since the last detach (cheap on swipe streams).
    /// </summary>
    public bool DetachKeyboard(string id, string reason)
    {
        var l = Link(id);
        if (l?.Control == null || !l.TakeKeyboardDetachRequest()) return false;
        var s = l.Control;
        bool ok = s?.DetachKeyboard() ?? false;
        LogKeyboard($"phone={l.Model} virtual keyboard detach ({reason}) queued={ok}");
        return ok;
    }

    private static void LogKeyboard(string line)
    {
        try
        {
            lock (PhoneLink.LogLock)
                System.IO.File.AppendAllText(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(PhoneLink.StatsPath)!, "keyboard_switch.log"),
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {line}{Environment.NewLine}");
        }
        catch { }
    }

    /// <summary>ITB3 phases 0..4 → engine down/move/up/cancel/tap. x, y are 0..65535 over the displayed image.</summary>
    public bool SendTouch(string id, int phase, int x, int y)
    {
        uint ph = phase switch { 0 => TouchDown, 1 => TouchMove, 2 => TouchUp, 3 => TouchCancel, 4 => TouchTap, _ => 0 };
        if (ph == 0) return false;
        var l = Link(id);
        bool ok = l?.Control?.Touch(ph, (ushort)Math.Clamp(x, 0, 65535), (ushort)Math.Clamp(y, 0, 65535)) ?? false;
        if (!ok) NoteInputFailure(l, id, "touch");
        return ok;
    }

    // ---- input failure log + recovery (fix12) ----
    private readonly Dictionary<string, (long LastLog, int Count, long LastRecover)> _inputFail = new();

    /// <summary>
    /// Logs (at most once per 5 s per phone, with the number of failures since the last line) that a touch/key/button
    /// could not be delivered. If the phone still shows a live picture but has no input-ready control session, the
    /// live session is restarted so control comes back instead of staying silently dead.
    /// </summary>
    private void NoteInputFailure(PhoneLink? l, string id, string what)
    {
        long now = Environment.TickCount64;
        bool recover = false;
        lock (_inputFail)
        {
            _inputFail.TryGetValue(id, out var f);
            f.Count++;
            if (now - f.LastLog >= 5000 || f.LastLog == 0)
            {
                l?.LogInput($"{what} not delivered (control {(l?.Control == null ? "not ready" : "rejected")}), failures={f.Count}, state={l?.State.ToString() ?? "none"}");
                f.LastLog = now; f.Count = 0;
            }
            if (l != null && l.Control == null && l.State == PhoneState.Streaming && now - f.LastRecover >= 10000)
            {
                f.LastRecover = now; recover = true;
            }
            _inputFail[id] = f;
        }
        if (recover) l!.RecoverControl("input while control not ready");
    }

    private readonly Dictionary<string, WheelState> _wheels = new();
    private sealed class WheelState { public double Pending; public bool Running; public int Rotation; }

    /// <summary>
    /// Mouse wheel over a phone screen → short vertical swipe on that phone. Wheel down (delta &lt; 0) swipes the finger
    /// up, which scrolls the content down; wheel up swipes down. Notches that arrive while a swipe is running are
    /// coalesced into the next swipe, so fast scrolling never queues up lag. rotationDegrees = preview rotation.
    /// </summary>
    public void SendWheel(string id, int delta, int rotationDegrees)
    {
        if (delta == 0 || Link(id) == null) return;
        WheelState w;
        lock (_wheels)
        {
            if (!_wheels.TryGetValue(id, out w!)) _wheels[id] = w = new WheelState();
            w.Pending = Math.Clamp(w.Pending + delta / 120.0, -6, 6);
            w.Rotation = rotationDegrees;
            if (w.Running) return;
            w.Running = true;
        }
        _ = Task.Run(() => WheelLoopAsync(id, w));
    }

    private async Task WheelLoopAsync(string id, WheelState w)
    {
        try
        {
            while (true)
            {
                double notches; int rot;
                lock (_wheels)
                {
                    notches = w.Pending; w.Pending = 0; rot = w.Rotation;
                    if (Math.Abs(notches) < 0.2) { w.Running = false; return; }
                }
                await WheelSwipeAsync(id, notches, rot).ConfigureAwait(false);
            }
        }
        catch { lock (_wheels) w.Running = false; }
    }

    private async Task WheelSwipeAsync(string id, double notches, int rot)
    {
        var l = Link(id);
        var s = l?.Control;
        if (s == null) { NoteInputFailure(l, id, "wheel"); return; }
        foreach (var (phase, x, y) in PhoneWheel.Gesture(notches, rot))
        {
            uint ph = phase switch { 0 => TouchDown, 1 => TouchMove, _ => TouchUp };
            if (!s.Touch(ph, x, y)) { NoteInputFailure(l, id, "wheel"); return; }
            if (phase != 2) await Task.Delay(phase == 0 ? 20 : 14).ConfigureAwait(false);
        }
    }



    public bool SendHardwareButton(string id, string button)
    {
        var l = Link(id);
        var s = l?.Control;
        if (s == null) { NoteInputFailure(l, id, "button " + button); return false; }
        switch (button)
        {
            case "home":
                // Face ID iPhones (e.g. iPhone 13 mini = iPhone14,4) have no Home button: go home with a bottom-edge swipe up.
                if (!HasHomeButton(l!.Model)) { _ = HomeSwipeAsync(s); return true; }
                return s.Button(ButtonHome, ButtonPhaseTap);
            case "lock": return s.Button(ButtonLock, ButtonPhaseTap);
            case "volUp": return s.Button(ButtonVolumeUp, ButtonPhaseTap);
            case "volDown": return s.Button(ButtonVolumeDown, ButtonPhaseTap);
            case "mute": return s.Button(ButtonMute, ButtonPhaseTap);
            case "rotate": return s.Rotate(RotateRight);
            case "rotateLeft": return s.Rotate(RotateLeft);
            case "back": _ = BackSwipeAsync(s); return true;
            default: return false;
        }
    }

    public bool Rotate(string id, bool right = true) => Link(id)?.Control?.Rotate(right ? RotateRight : RotateLeft) ?? false;

    /// <summary>True for iPhones with a physical Home button (8 and older, SE 2/3). Unknown models are treated as Face ID.</summary>
    internal static bool HasHomeButton(string? model)
    {
        if (string.IsNullOrEmpty(model) || !model.StartsWith("iPhone", StringComparison.Ordinal)) return false;
        var parts = model[6..].Split(',');
        if (parts.Length != 2 || !int.TryParse(parts[0], out var major) || !int.TryParse(parts[1], out var minor)) return false;
        if (major < 10) return true;
        if (major == 10) return minor is not (3 or 6); // iPhone X = 10,3 / 10,6
        return (major == 12 && minor == 8) || (major == 14 && minor == 6); // SE 2nd / 3rd gen
    }

    /// <summary>Home on Face ID iPhones: quick swipe up from the bottom edge.</summary>
    private static async Task HomeSwipeAsync(EngineSession s)
    {
        const ushort x = 32768;
        if (!s.Touch(TouchDown, x, 65400)) return;
        foreach (var y in new ushort[] { 62000, 56000, 48000, 40000, 33000 }) { await Task.Delay(12); s.Touch(TouchMove, x, y); }
        await Task.Delay(12);
        s.Touch(TouchUp, x, 28000);
    }

    /// <summary>iOS has no back key: a left-edge swipe does "back" in most apps.</summary>
    private static async Task BackSwipeAsync(EngineSession s)
    {
        const ushort y = 32768;
        if (!s.Touch(TouchDown, 300, y)) return;
        foreach (var x in new ushort[] { 6000, 13000, 20000, 27000 }) { await Task.Delay(16); s.Touch(TouchMove, x, y); }
        await Task.Delay(16);
        s.Touch(TouchUp, 30000, y);
    }

    /// <summary>Types text as HID key taps (printable ASCII, \n, \b, \t). Returns how many characters were sent.</summary>
    public int SendKeyboard(string id, string text)
    {
        var l = Link(id);
        var s = l?.Control;
        if (s == null) { NoteInputFailure(l, id, "keyboard"); return 0; }
        l!.NoteKeyboardInput();
        int n = 0;
        foreach (var ch in text)
        {
            if (!HidKeys.TryMap(ch, out var usage, out var mods)) continue;
            if (s.Key(KeyTap, usage, mods)) n++;
            else { NoteInputFailure(l, id, "keyboard"); break; }
        }
        return n;
    }

    public bool SendKeyUsage(string id, ushort usage, byte mods = 0) => SendKeyPhase(id, KeyTap, usage, mods);

    /// <summary>Sends one keyboard phase: KeyDown=1, KeyUp=2, KeyCancelAll=3, KeyTap=4. KeyDown stays held until KeyUp.</summary>
    public bool SendKeyPhase(string id, uint phase, ushort usage, byte mods = 0)
    {
        var l = Link(id);
        if (phase != KeyCancelAll) l?.NoteKeyboardInput();
        bool ok = l?.Control?.Key(phase, phase == KeyCancelAll ? (ushort)0 : usage, phase == KeyCancelAll ? (byte)0 : mods) ?? false;
        if (!ok) NoteInputFailure(l, id, $"key phase {phase} 0x{usage:X2}+0x{mods:X2}");
        return ok;
    }

    // ================= pairing =================
    private EngineSession? _pairing;
    private MdnsAdvertiser? _advertiser;
    private readonly object _pairLock = new();
    public bool Pairing { get { lock (_pairLock) return _pairing != null; } }

    /// <summary>Starts one Pairable Host attempt: binds the engine listener, advertises _remotepairing-pairable-host._tcp, shows the PIN.</summary>
    public void StartPairing()
    {
        lock (_pairLock)
        {
            if (_pairing != null) return;
            if (!EngineReady) throw new InvalidOperationException(Loc.F("ErrEngineLoad", EngineError ?? ""));
            if (!TapEngineNative.Has(RequiredPairing)) throw new InvalidOperationException(Loc.T("ErrEngineNoPair"));
            var c = Controller;
            string display = "iToriBridge " + PcName;
            if (display.Length > 64) display = display[..64];
            var s = CreatePairingSession(c, display);
            _pairing = s;
            try { s.Start(); }
            catch { _pairing = null; s.Dispose(); throw; }
            PairingStatus?.Invoke(Loc.T("PairPreparing"), null);
            _ = Task.Run(() => WatchPairingAsync(s));
        }
    }

    private unsafe EngineSession CreatePairingSession(ControllerIdentityRecord c, string display)
    {
        EngineSession? s = null;
        s = EngineSession.CreatePairing(c, display, Model, ev => OnPairingEvent(s!, c, display, ev));
        return s;
    }

    private async Task WatchPairingAsync(EngineSession session)
    {
        var done = await Task.WhenAny(session.Ended.Task, Task.Delay(TimeSpan.FromMinutes(5)));
        if (done != session.Ended.Task) session.Cancel();
        var result = await session.Ended.Task;
        lock (_pairLock)
        {
            _advertiser?.Dispose(); _advertiser = null;
            if (_pairing == session) _pairing = null;
        }
        session.Dispose();
        if (result == null) PairingStatus?.Invoke(Loc.T("PairCompleteShort"), true);
        else PairingStatus?.Invoke(result == "cancelled" || result == "disposed" ? Loc.T("PairCancelled") : Loc.F("PairFailed", EngineException.Friendly(result)), false);
        Raise();
    }

    public void CancelPairing()
    {
        EngineSession? s;
        lock (_pairLock) s = _pairing;
        s?.Cancel();
    }

    private unsafe void OnPairingEvent(EngineSession s, ControllerIdentityRecord c, string display, DhEvent* ev)
    {
        switch (ev->Kind)
        {
            case EvPairingListenerReady:
            {
                int port = (int)ev->Value;
                var host = "itoribridge-" + c.Identifier.Replace("-", "")[..12].ToLowerInvariant();
                var adv = new MdnsAdvertiser(MdnsAdvertiser.PairableHostType, c.Identifier, host, port,
                    MdnsAdvertiser.PairableHostTxt(display, c.Identifier, c.AlternateIrkBytes, Model));
                lock (_pairLock) { _advertiser?.Dispose(); _advertiser = adv; }
                adv.Start();
                PairingStatus?.Invoke(adv.ServingOn.Count > 0
                    ? Loc.F("PairSearching", display)
                    : Loc.T("PairNoNetwork"), null);
                break;
            }
            case EvPairingCode:
                PairingCode?.Invoke(ev->Payload.ToUtf8());
                PairingStatus?.Invoke(Loc.T("PairEnterPin"), null);
                break;
            case EvPairRecordProvisional:
            case EvPairRecordCommitted:
            {
                bool committed = ev->Kind == EvPairRecordCommitted;
                bool ok = false;
                if (ev->Peer != null)
                {
                    var peer = ev->Peer;
                    var rec = new PairedPhone
                    {
                        DeviceId = peer->DeviceId.ToUtf8(), AccountIdentifier = peer->AccountIdentifier.ToUtf8(), PeerIdentifier = peer->PeerIdentifier.ToUtf8(),
                        PeerPublicKey = Convert.ToBase64String(peer->PeerPublicKey.ToArray()), Irk = Convert.ToBase64String(peer->PeerAlternateIrk.ToArray()),
                        Name = peer->DisplayName.ToUtf8(), Model = peer->ProductType.ToUtf8(), Completion = committed ? "committed" : "provisional",
                    };
                    lock (_lock)
                    {
                        var old = _store.Phones.FirstOrDefault(p => p.WireId == rec.WireId || (p.PeerIdentifier.Length > 0 && p.PeerIdentifier == rec.PeerIdentifier));
                        if (old != null)
                        {
                            rec.PairedAt = old.PairedAt; // keep its place in the maxDevices order
                            if (!string.IsNullOrWhiteSpace(old.Name) && old.Name != rec.Name && committed) rec.Name = old.Name;
                            _store.Phones.Remove(old);
                        }
                        if (rec.Name.Length == 0) rec.Name = Loc.F("DefaultSubPhoneName", _store.Phones.Count + 1);
                        _store.Phones.Add(rec);
                        ok = PairingStore.Save(_store);
                    }
                }
                s.CompletePersistence(ev->RequestId, ok);
                PairingStatus?.Invoke(ok ? (committed ? Loc.T("PairSavedFinishing") : Loc.T("PairVerifiedSaving")) : Loc.T("PairSaveFailed"), null);
                break;
            }
        }
    }
}

/// <summary>ASCII → USB HID Keyboard/Keypad usage + modifier (bit 1 = left shift).</summary>
public static class HidKeys
{
    private const byte Shift = 0x02;
    private const string Row1 = "1234567890", Row1S = "!@#$%^&*()";
    private const string Sym = "-=[]\\;'\u0060,./", SymS = "_+{}|:\"~<>?";
    private static readonly ushort[] SymUsage = { 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38 };

    public static bool TryMap(char c, out ushort usage, out byte mods)
    {
        mods = 0; usage = 0;
        if (c is >= 'a' and <= 'z') { usage = (ushort)(0x04 + c - 'a'); return true; }
        if (c is >= 'A' and <= 'Z') { usage = (ushort)(0x04 + c - 'A'); mods = Shift; return true; }
        int i = Row1.IndexOf(c);
        if (i >= 0) { usage = (ushort)(0x1E + i); return true; }
        i = Row1S.IndexOf(c);
        if (i >= 0) { usage = (ushort)(0x1E + i); mods = Shift; return true; }
        i = Sym.IndexOf(c);
        if (i >= 0) { usage = SymUsage[i]; return true; }
        i = SymS.IndexOf(c);
        if (i >= 0) { usage = SymUsage[i]; mods = Shift; return true; }
        switch (c)
        {
            case '\n': case '\r': usage = 0x28; return true;
            case '\b': usage = 0x2A; return true;
            case '\t': usage = 0x2B; return true;
            case ' ': usage = 0x2C; return true;
            case '\u001b': usage = 0x29; return true;
        }
        return false;
    }
}
