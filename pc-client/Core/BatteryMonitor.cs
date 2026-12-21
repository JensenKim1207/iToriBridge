using System.IO;
using System.Net;
using System.Net.Sockets;

namespace IToriBridge.Core;

public sealed record BatteryPhoneHint(string WireId, string Name, string Model, string Address);

/// <summary>Polls iPhone battery over lockdownd on a background thread. Never blocks the UI.</summary>
public sealed class BatteryMonitor : IDisposable
{
    private readonly Func<IReadOnlyList<BatteryPhoneHint>> _phones;
    private readonly Dictionary<string, BatteryInfo> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();
    private CancellationTokenSource? _cts;
    private readonly SemaphoreSlim _pollGate = new(1, 1);
    public event Action? Updated;

    public BatteryMonitor(Func<IReadOnlyList<BatteryPhoneHint>> phones) => _phones = phones;

    public BatteryInfo? Get(string wireId)
    {
        lock (_lock) return _cache.TryGetValue(wireId, out var b) ? b : null;
    }

    public void Start()
    {
        if (_cts != null) return;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _ = Task.Run(() => LoopAsync(ct));
    }

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch { }
    }

    private async Task LoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try { await PollOnceAsync(ct); } catch { }
            try { await Task.Delay(60000, ct); } catch { return; }
        }
    }

    public async Task PollOnceAsync(CancellationToken ct)
    {
        if (!await _pollGate.WaitAsync(0, ct)) return;
        try { await PollOnceCoreAsync(ct); }
        finally { _pollGate.Release(); }
    }

    private async Task PollOnceCoreAsync(CancellationToken ct)
    {
        var phones = _phones();
        var usb = await Usbmux.ListDevicesAsync(ct);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var dev in usb)
        {
            if (ct.IsCancellationRequested) return;
            var info = await ReadUsbAsync(dev, ct);
            if (info == null) continue;
            var id = Match(phones, info.Value.Identity, dev.Serial);
            if (id == null) continue;
            Store(id, info.Value.Battery);
            seen.Add(id);
        }

        foreach (var p in phones)
        {
            if (seen.Contains(p.WireId)) continue;
            var host = HostOf(p.Address);
            if (host == null) continue;
            var info = await ReadWifiAsync(host, ct);
            if (info == null) continue;
            var id = Match(phones, info.Value.Identity, info.Value.Identity.Udid) ?? p.WireId;
            if (!string.Equals(id, p.WireId, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(info.Value.Identity.Udid, p.WireId, StringComparison.OrdinalIgnoreCase)
                && Match(phones, info.Value.Identity, "") == null)
                continue;
            Store(id, info.Value.Battery);
        }
        try { Updated?.Invoke(); } catch { }
    }

    private void Store(string id, BatteryInfo b)
    {
        lock (_lock) _cache[id] = b;
    }

    private async Task<(LockdownDeviceInfo Identity, BatteryInfo Battery)?> ReadUsbAsync(UsbmuxDevice dev, CancellationToken ct)
    {
        Socket? sock = null;
        try
        {
            sock = await Usbmux.ConnectAsync(dev.DeviceId, LockdownClient.LockdownPort, ct);
            if (sock == null) return null;
            await using var stream = new NetworkStream(sock, ownsSocket: true);
            sock = null;
            return await ReadStreamAsync(stream, dev.Serial, ct);
        }
        catch { return null; }
        finally { sock?.Dispose(); }
    }

    private async Task<(LockdownDeviceInfo Identity, BatteryInfo Battery)?> ReadWifiAsync(string host, CancellationToken ct)
    {
        try
        {
            var stream = await LockdownClient.OpenTcpAsync(host, ct);
            if (stream == null) return null;
            await using (stream) return await ReadStreamAsync(stream, "", ct);
        }
        catch { return null; }
    }

    private async Task<(LockdownDeviceInfo Identity, BatteryInfo Battery)?> ReadStreamAsync(Stream stream, string serialHint, CancellationToken ct)
    {
        var identity = await LockdownClient.QueryIdentityAsync(stream, ct);
        if (identity == null) return null;
        var udid = identity.Udid.Length > 0 ? identity.Udid : serialHint;
        if (udid.Length == 0)
        {
            // Wi-Fi lockdownd returns GetProhibited for UniqueDeviceID before StartSession.
            // Match by DeviceName + ProductType, then use that phone's WireId (the UDID) for the pair record.
            var matched = Match(_phones(), identity, "");
            if (matched != null) udid = matched;
        }
        var pair = PairRecord.LoadFromDisk(udid);
        if (pair == null) return null;
        var battery = await LockdownClient.ReadBatteryAsync(stream, pair, ct);
        if (battery == null) return null;
        return (identity with { Udid = udid }, battery);
    }

    public static string? Match(IReadOnlyList<BatteryPhoneHint> phones, LockdownDeviceInfo id, string serial)
    {
        string udid = id.Udid.Length > 0 ? id.Udid : serial;
        if (udid.Length > 0)
        {
            var byId = phones.FirstOrDefault(p => string.Equals(p.WireId, udid, StringComparison.OrdinalIgnoreCase)
                || string.Equals(p.WireId.Replace("-", ""), udid.Replace("-", ""), StringComparison.OrdinalIgnoreCase));
            if (byId != null) return byId.WireId;
        }
        if (id.DeviceName.Length > 0)
        {
            var byName = phones.Where(p => string.Equals(p.Name, id.DeviceName, StringComparison.OrdinalIgnoreCase)).ToList();
            if (byName.Count == 1) return byName[0].WireId;
            if (id.ProductType.Length > 0)
            {
                var both = byName.Where(p => string.Equals(p.Model, id.ProductType, StringComparison.OrdinalIgnoreCase)).ToList();
                if (both.Count == 1) return both[0].WireId;
            }
        }
        if (id.ProductType.Length > 0)
        {
            var byModel = phones.Where(p => string.Equals(p.Model, id.ProductType, StringComparison.OrdinalIgnoreCase)).ToList();
            if (byModel.Count == 1) return byModel[0].WireId;
        }
        return null;
    }

    public static string? HostOf(string address)
    {
        if (string.IsNullOrWhiteSpace(address)) return null;
        var s = address.Trim();
        int colon = s.LastIndexOf(':');
        if (colon > 0 && s.IndexOf(':') == colon) s = s[..colon];
        if (IPAddress.TryParse(s, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork) return s;
        return null;
    }

    public static string FormatBadge(BatteryInfo b) =>
        (b.IsCharging || b.ExternalConnected ? "⚡ " : "") + b.Percent + "%";
}
