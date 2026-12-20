using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;

namespace IToriBridge.Core;

public enum SubPhoneMode { Searching, Usb, WiFi, Manual }
public enum UsbRoute { None, Usbmux, Ncm }

/// <summary>Where the sub-iPhone can be reached right now.</summary>
public sealed record SubPhoneState(
    SubPhoneMode Mode, UsbRoute Route, string? UsbName, bool UsbPresent,
    IPEndPoint? Endpoint, int UsbmuxDevice, int UsbmuxPort,
    int Candidates, bool Reachable, long Ms)
{
    public static readonly SubPhoneState Initial = new(SubPhoneMode.Searching, UsbRoute.None, null, false, null, 0, 0, 0, false, 0);

    /// <summary>Short text for the path: "USB (usbmuxd :52134)", "USB [fe80::1%12]:52134", "192.168.0.40:52134".</summary>
    public string PathText => Mode switch
    {
        SubPhoneMode.Usb when Route == UsbRoute.Usbmux => "USB (usbmuxd :" + UsbmuxPort + ")",
        SubPhoneMode.Usb => "USB " + Endpoint,
        _ => Endpoint?.ToString() ?? "-",
    };
}

/// <summary>
/// Finds the sub-iPhone every 2 seconds and keeps the best path:
/// 1) USB: Apple USB Ethernet (NCM) + mDNS _remotepairing._tcp, or a usbmuxd tunnel to the Remote Pairing port.
/// 2) Wi-Fi: mDNS _remotepairing._tcp on the LAN gives the real IPv4 and dynamic port.
/// Plugging USB in switches to USB; unplugging switches back to Wi-Fi. A manual address in Settings overrides both.
/// </summary>
public sealed class SubPhoneLocator : IDisposable
{
    private sealed record UsbPath(UsbRoute Route, IPEndPoint? Endpoint, int Device, int Port, long Ms);

    private readonly Func<AppSettings> _settings;
    private readonly SemaphoreSlim _wake = new(0, 1);
    private CancellationTokenSource? _cts;
    private volatile SubPhoneState _state = SubPhoneState.Initial;

    private UsbPath? _usb;
    private DateTime _usbCheckedAt = DateTime.MinValue;
    private IPEndPoint? _wifiEp;
    private bool _wifiOk;
    private long _wifiMs;
    private int _wifiCount, _wifiMiss;
    private DateTime _wifiAt = DateTime.MinValue, _wifiProbeAt = DateTime.MinValue;
    private IPEndPoint? _manualEp;
    private bool _manualOk;
    private long _manualMs;
    private DateTime _manualProbeAt = DateTime.MinValue;

    public SubPhoneState State => _state;
    /// <summary>Identifier and port learned from the phone itself; the window saves them so the same phone is picked next time.</summary>
    public string? LearnedId { get; private set; }
    public int LearnedPort { get; private set; }
    /// <summary>Latest rotating auth tags from the phone's _remotepairing._tcp TXT record (synced to the account so the main phone never uses stale ones).</summary>
    public IReadOnlyList<string> LearnedAuthTags { get; private set; } = Array.Empty<string>();
    public event Action? Changed;

    public SubPhoneLocator(Func<AppSettings> settings) { _settings = settings; }

    public void Start()
    {
        if (_cts != null) return;
        var s = _settings();
        LearnedId = s.SubPhoneId;
        LearnedPort = s.LastSubPort;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _ = Task.Run(() => LoopAsync(ct));
    }

    /// <summary>Look again now (after a failed connection or a settings change).</summary>
    public void Rescan()
    {
        _usbCheckedAt = DateTime.MinValue;
        _wifiAt = DateTime.MinValue;
        _wifiProbeAt = DateTime.MinValue;
        _manualProbeAt = DateTime.MinValue;
        try { _wake.Release(); } catch (SemaphoreFullException) { }
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await TickAsync(ct); } catch (OperationCanceledException) { return; } catch { }
            try { await _wake.WaitAsync(TimeSpan.FromSeconds(2), ct); } catch (OperationCanceledException) { return; }
        }
    }

    private async Task TickAsync(CancellationToken ct)
    {
        var s = _settings();
        var now = DateTime.UtcNow;

        // USB presence (cheap): usbmuxd device list, Apple NCM adapter, Windows USB device name.
        var mux = (await Usbmux.ListDevicesAsync(ct)).Where(d => d.ConnectionType.Equals("USB", StringComparison.OrdinalIgnoreCase)).ToList();
        var ncm = AppleUsbNet.Find();
        var usbName = UsbDetector.FindIphone();
        bool usbPresent = mux.Count > 0 || ncm.Count > 0 || usbName != null;

        if (s.SubPhoneManual)
        {
            _usb = null;
            if (IPAddress.TryParse(s.TargetAddress, out var ip))
            {
                var ep = new IPEndPoint(ip, s.TargetPort);
                if (!ep.Equals(_manualEp) || now - _manualProbeAt > TimeSpan.FromSeconds(10))
                {
                    _manualProbeAt = now;
                    (_manualOk, _manualMs) = await SelfCheck.ProbeAsync(ep, 2000);
                }
                _manualEp = ep;
                Publish(new SubPhoneState(SubPhoneMode.Manual, UsbRoute.None, usbName, usbPresent, ep, 0, 0, 0, _manualOk, _manualMs));
            }
            else Publish(SubPhoneState.Initial with { UsbName = usbName, UsbPresent = usbPresent });
            return;
        }

        // Priority 1: USB. Drop it the moment the phone is unplugged; otherwise re-check now and then.
        if (!usbPresent) _usb = null;
        else if (now - _usbCheckedAt > TimeSpan.FromSeconds(_usb == null ? 4 : 15))
        {
            _usbCheckedAt = now;
            _usb = await ResolveUsbAsync(mux, ncm, ct);
        }

        // Priority 2: Wi-Fi. Searched often while there is no USB path; rarely while on USB (only to learn the port).
        if (now - _wifiAt > TimeSpan.FromSeconds(_usb == null ? 4 : 30))
        {
            _wifiAt = now;
            await DiscoverWifiAsync(ct);
        }

        if (_usb != null)
            Publish(new SubPhoneState(SubPhoneMode.Usb, _usb.Route, usbName ?? "iPhone", true, _usb.Endpoint, _usb.Device, _usb.Port, _wifiCount, true, _usb.Ms));
        else if (_wifiEp != null && _wifiOk)
            Publish(new SubPhoneState(SubPhoneMode.WiFi, UsbRoute.None, usbName, usbPresent, _wifiEp, 0, 0, _wifiCount, true, _wifiMs));
        else
            Publish(new SubPhoneState(SubPhoneMode.Searching, UsbRoute.None, usbName, usbPresent, _wifiEp, 0, 0, _wifiCount, false, 0));
    }

    private void Publish(SubPhoneState next)
    {
        if (next == _state) return;
        _state = next;
        Changed?.Invoke();
    }

    private void Learn(string? id, int port, IReadOnlyList<string>? tags = null)
    {
        bool changed = false;
        if (!string.IsNullOrEmpty(id) && id != LearnedId) { LearnedId = id; changed = true; }
        if (port > 0 && port != LearnedPort) { LearnedPort = port; changed = true; }
        if (tags is { Count: > 0 } && !tags.SequenceEqual(LearnedAuthTags)) { LearnedAuthTags = tags.ToArray(); changed = true; }
        if (changed) Changed?.Invoke();
    }

    private IEnumerable<int> CandidatePorts() =>
        new[] { _wifiEp?.Port ?? 0, LearnedPort, BridgeDefaults.Port }.Where(p => p is > 0 and < 65536).Distinct();

    private async Task<UsbPath?> ResolveUsbAsync(List<UsbmuxDevice> mux, List<System.Net.NetworkInformation.NetworkInterface> ncm, CancellationToken ct)
    {
        // a) Apple USB Ethernet (NCM): the phone announces _remotepairing._tcp with its real port on the USB link.
        if (ncm.Count > 0)
        {
            var found = await Mdns.BrowseAsync(ncm, 900, ct);
            foreach (var svc in found)
                foreach (var a in svc.Addresses.OrderBy(a => a.AddressFamily == AddressFamily.InterNetworkV6 ? 0 : 1))
                {
                    var ep = new IPEndPoint(a, svc.Port);
                    var (ok, ms) = await SelfCheck.ProbeAsync(ep, 1500);
                    if (ok) { Learn(svc.Identifier, svc.Port, svc.AuthTags); return new UsbPath(UsbRoute.Ncm, ep, 0, svc.Port, ms); }
                }
        }
        // b) usbmuxd tunnel to the Remote Pairing port (discovered port first, then the last known one, then 49152).
        foreach (var d in mux)
            foreach (var port in CandidatePorts())
            {
                var sw = Stopwatch.StartNew();
                using var sock = await Usbmux.ConnectAsync(d.DeviceId, port, ct);
                if (sock != null) { Learn(null, port); return new UsbPath(UsbRoute.Usbmux, null, d.DeviceId, port, Math.Max(1, sw.ElapsedMilliseconds)); }
            }
        return null;
    }

    private async Task DiscoverWifiAsync(CancellationToken ct)
    {
        var found = (await Mdns.BrowseAsync(AppleUsbNet.Lan(), 1200, ct))
            .Where(x => x.Addresses.Any(a => a.AddressFamily == AddressFamily.InterNetwork))
            .GroupBy(x => x.Identifier).Select(g => g.First()).ToList();
        _wifiCount = found.Count;
        if (found.Count == 0)
        {
            // keep the last address through two missed answers (mDNS replies can be dropped)
            if (++_wifiMiss >= 3) { _wifiEp = null; _wifiOk = false; }
            return;
        }
        _wifiMiss = 0;
        var want = LearnedId;
        var match = want == null ? null : found.FirstOrDefault(x => x.Identifier == want);
        var pick = match ?? found[0];
        var ep = new IPEndPoint(pick.Addresses.First(a => a.AddressFamily == AddressFamily.InterNetwork), pick.Port);
        var now = DateTime.UtcNow;
        if (!ep.Equals(_wifiEp) || !_wifiOk || now - _wifiProbeAt > TimeSpan.FromSeconds(15))
        {
            _wifiProbeAt = now;
            (_wifiOk, _wifiMs) = await SelfCheck.ProbeAsync(ep, 2000);
        }
        _wifiEp = ep;
        // Only remember an identity that is not a guess between several iPhones.
        if (_wifiOk && (match != null || found.Count == 1)) Learn(pick.Identifier, pick.Port, pick.AuthTags);
    }

    /// <summary>Opens a byte stream to the sub-iPhone on the active path; falls back from USB to Wi-Fi if USB fails.</summary>
    public async Task<(Stream Stream, string Path)> OpenAsync(CancellationToken ct)
    {
        var st = _state;
        if (st.Mode == SubPhoneMode.Usb && st.Route == UsbRoute.Usbmux)
        {
            var sock = await Usbmux.ConnectAsync(st.UsbmuxDevice, st.UsbmuxPort, ct);
            if (sock != null) { sock.NoDelay = true; return (new NetworkStream(sock, ownsSocket: true), st.PathText); }
        }
        else if (st.Endpoint != null && st.Mode != SubPhoneMode.Searching)
        {
            try { return (await ConnectTcpAsync(st.Endpoint, ct), st.PathText); } catch { }
        }
        if (st.Mode == SubPhoneMode.Usb && _wifiEp != null)
        {
            try { return (await ConnectTcpAsync(_wifiEp, ct), _wifiEp.ToString()); } catch { }
        }
        if (st.Mode == SubPhoneMode.Searching && st.Endpoint != null)
        {
            try { return (await ConnectTcpAsync(st.Endpoint, ct), st.Endpoint.ToString()); } catch { }
        }
        Rescan();
        throw new IOException(Loc.T("ErrNoSubPhone"));
    }

    /// <summary>
    /// Step 2 (ITB2): opens the sub-iPhone's secure-tunnel listener on <paramref name="targetPort"/> over the active path,
    /// falling back to the Wi-Fi address if the primary path fails.
    /// </summary>
    public async Task<(Stream Stream, string Path)> OpenPortAsync(int targetPort, CancellationToken ct)
    {
        if (targetPort is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(targetPort));
        var st = _state;
        if (st.Mode == SubPhoneMode.Usb && st.Route == UsbRoute.Ncm && st.Endpoint != null)
        {
            var ep = new IPEndPoint(st.Endpoint.Address, targetPort);
            try { return (await ConnectTcpAsync(ep, ct), "USB " + ep); } catch { }
        }
        else if (st.Mode == SubPhoneMode.Usb && st.Route == UsbRoute.Usbmux)
        {
            var sock = await Usbmux.ConnectAsync(st.UsbmuxDevice, targetPort, ct);
            if (sock != null) { sock.NoDelay = true; return (new NetworkStream(sock, ownsSocket: true), "USB (usbmuxd :" + targetPort + ")"); }
        }
        else if (st.Endpoint != null)
        {
            var ep = new IPEndPoint(st.Endpoint.Address, targetPort);
            try { return (await ConnectTcpAsync(ep, ct), ep.ToString()); } catch { }
        }
        if (_wifiEp != null && !(st.Mode != SubPhoneMode.Usb && st.Endpoint != null && st.Endpoint.Address.Equals(_wifiEp.Address)))
        {
            var ep = new IPEndPoint(_wifiEp.Address, targetPort);
            try { return (await ConnectTcpAsync(ep, ct), ep.ToString()); } catch { }
        }
        Rescan();
        throw new IOException(Loc.T("ErrNoSubPhone"));
    }

    /// <summary>Connection check: open and close the active path once and time it.</summary>
    public async Task<(bool Ok, long Ms)> ProbeActiveAsync(CancellationToken ct)
    {
        var st = _state;
        var sw = Stopwatch.StartNew();
        if (st.Mode == SubPhoneMode.Usb && st.Route == UsbRoute.Usbmux)
        {
            using var sock = await Usbmux.ConnectAsync(st.UsbmuxDevice, st.UsbmuxPort, ct);
            return (sock != null, Math.Max(1, sw.ElapsedMilliseconds));
        }
        if (st.Endpoint == null) return (false, 0);
        return await SelfCheck.ProbeAsync(st.Endpoint, 3000);
    }

    private static async Task<Stream> ConnectTcpAsync(IPEndPoint ep, CancellationToken ct)
    {
        var sock = new Socket(ep.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
        t.CancelAfter(TimeSpan.FromSeconds(5));
        try { await sock.ConnectAsync(ep, t.Token); }
        catch { sock.Dispose(); throw; }
        return new NetworkStream(sock, ownsSocket: true);
    }

    public void Dispose() { _cts?.Cancel(); _cts = null; }
}
