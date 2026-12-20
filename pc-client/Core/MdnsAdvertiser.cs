using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace IToriBridge.Core;

/// <summary>
/// Minimal RFC 6762/6763 mDNS responder for one service instance (PTR + SRV + TXT + A/AAAA).
/// Used during pairing to publish this PC as "_remotepairing-pairable-host._tcp.local." so a sub-iPhone can find it.
/// Binds UDP 5353 on each LAN / Apple-USB interface address (never a wildcard) and answers queries; also announces unsolicited.
/// </summary>
public sealed class MdnsAdvertiser : IDisposable
{
    public const string PairableHostType = "_remotepairing-pairable-host._tcp.local";
    private const string ServicesMeta = "_services._dns-sd._udp.local";
    private const ushort TypeA = 1, TypePtr = 12, TypeTxt = 16, TypeAaaa = 28, TypeSrv = 33, TypeAny = 255;
    private static readonly IPAddress Group4 = IPAddress.Parse("224.0.0.251");
    private static readonly IPAddress Group6 = IPAddress.Parse("ff02::fb");

    private readonly string _serviceType;
    private readonly string _instanceFqdn;
    private readonly string _hostFqdn;
    private readonly int _port;
    private readonly IReadOnlyList<KeyValuePair<string, string>> _txt;
    private readonly List<(Socket Sock, IPAddress Local, IPEndPoint Group)> _socks = new();
    private CancellationTokenSource? _cts;

    /// <summary>Interface addresses actually serving (for the UI / diagnostics).</summary>
    public IReadOnlyList<IPAddress> ServingOn => _socks.Select(s => s.Local).ToList();

    public MdnsAdvertiser(string serviceType, string instanceName, string hostLabel, int port, IReadOnlyList<KeyValuePair<string, string>> txt)
    {
        _serviceType = serviceType.TrimEnd('.');
        _instanceFqdn = instanceName + "." + _serviceType;
        _hostFqdn = hostLabel.TrimEnd('.') + ".local";
        _port = port;
        _txt = txt;
    }

    /// <summary>TXT for a Pairable Host, exactly as Device Hub publishes it (name, identifier, authTag, model, flags=1, ver=26, minVer=17).</summary>
    public static List<KeyValuePair<string, string>> PairableHostTxt(string displayName, string identifier, ReadOnlySpan<byte> alternateIrk, string model) => new()
    {
        new("name", displayName),
        new("identifier", identifier),
        new("authTag", AuthTag.ComputeBase64(alternateIrk, identifier)),
        new("model", model),
        new("flags", "1"),
        new("ver", "26"),
        new("minVer", "17"),
    };

    public void Start()
    {
        if (_cts != null) return;
        _cts = new CancellationTokenSource();
        foreach (var nic in Interfaces())
        {
            bool apple = AppleUsbNet.IsAppleUsb(nic);
            IPInterfaceProperties props;
            try { props = nic.GetIPProperties(); } catch { continue; }
            foreach (var ua in props.UnicastAddresses)
            {
                var ip = ua.Address;
                if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) continue;
                if (ip.AddressFamily == AddressFamily.InterNetwork)
                {
                    if (!apple && !NetworkInfo.IsPrivateLan(ip)) continue;
                    TryOpen(ip, new IPEndPoint(Group4, 5353));
                }
                else if (apple && ip.AddressFamily == AddressFamily.InterNetworkV6 && ip.IsIPv6LinkLocal)
                {
                    TryOpen(ip, new IPEndPoint(new IPAddress(Group6.GetAddressBytes(), ip.ScopeId), 5353));
                }
            }
        }
        var ct = _cts.Token;
        foreach (var s in _socks) _ = Task.Run(() => ReceiveLoopAsync(s.Sock, s.Local, s.Group, ct));
        _ = Task.Run(() => AnnounceLoopAsync(ct));
    }

    private static IEnumerable<NetworkInterface> Interfaces()
    {
        NetworkInterface[] all;
        try { all = NetworkInterface.GetAllNetworkInterfaces(); } catch { yield break; }
        foreach (var n in all)
        {
            if (n.OperationalStatus != OperationalStatus.Up || n.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            if (NetworkInfo.IsTailscaleNic(n)) continue; // no multicast on Tailscale
            yield return n;
        }
    }

    private void TryOpen(IPAddress local, IPEndPoint group)
    {
        Socket? s = null;
        try
        {
            BindGuard.ValidateAny(local);
            s = new Socket(local.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            s.Bind(new IPEndPoint(local, 5353)); // one interface address, never 0.0.0.0
            if (local.AddressFamily == AddressFamily.InterNetwork)
            {
                s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(Group4, local));
                s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, local.GetAddressBytes());
                s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 255);
            }
            else
            {
                s.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.AddMembership, new IPv6MulticastOption(Group6, local.ScopeId));
                s.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.MulticastInterface, (int)local.ScopeId);
                s.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.MulticastTimeToLive, 255);
            }
            _socks.Add((s, local, group));
        }
        catch { s?.Dispose(); }
    }

    private async Task AnnounceLoopAsync(CancellationToken ct)
    {
        int[] delays = { 0, 1000, 2000, 4000 };
        foreach (var d in delays)
        {
            try { await Task.Delay(d, ct); } catch { return; }
            AnnounceAll(ttlScale: 1);
        }
        while (!ct.IsCancellationRequested)
        {
            try { await Task.Delay(15000, ct); } catch { return; }
            AnnounceAll(ttlScale: 1);
        }
    }

    private void AnnounceAll(int ttlScale)
    {
        foreach (var (sock, local, group) in _socks.ToArray())
        {
            try { sock.SendTo(BuildResponse(0, local, Want.All, ttlScale), group); } catch { }
        }
    }

    [Flags] private enum Want { None = 0, Ptr = 1, SrvTxt = 2, Addr = 4, Meta = 8, All = Ptr | SrvTxt | Addr }

    private async Task ReceiveLoopAsync(Socket sock, IPAddress local, IPEndPoint group, CancellationToken ct)
    {
        var buf = new byte[9000];
        EndPoint any = local.AddressFamily == AddressFamily.InterNetwork ? new IPEndPoint(IPAddress.Any, 0) : new IPEndPoint(IPAddress.IPv6Any, 0);
        while (!ct.IsCancellationRequested)
        {
            SocketReceiveFromResult r;
            try { r = await sock.ReceiveFromAsync(buf, SocketFlags.None, any, ct); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch { await Task.Delay(50, CancellationToken.None); continue; }
            try
            {
                var from = (IPEndPoint)r.RemoteEndPoint;
                var (id, want, unicast) = ParseQuery(buf.AsSpan(0, r.ReceivedBytes));
                if (want == Want.None) continue;
                bool legacy = from.Port != 5353;
                var packet = BuildResponse(legacy ? id : (ushort)0, local, want, 1);
                await sock.SendToAsync(packet, SocketFlags.None, unicast || legacy ? from : group, ct);
            }
            catch { }
        }
    }

    private (ushort Id, Want Want, bool Unicast) ParseQuery(ReadOnlySpan<byte> p)
    {
        if (p.Length < 12 || (p[2] & 0x80) != 0) return (0, Want.None, false); // queries only
        ushort id = (ushort)(p[0] << 8 | p[1]);
        int qd = p[4] << 8 | p[5];
        int off = 12;
        var want = Want.None;
        bool unicast = false;
        for (int i = 0; i < qd && off < p.Length; i++)
        {
            var name = ReadName(p, ref off);
            if (off + 4 > p.Length) break;
            int type = p[off] << 8 | p[off + 1];
            int cls = p[off + 2] << 8 | p[off + 3];
            off += 4;
            bool hit = false;
            if (Eq(name, _serviceType) && (type == TypePtr || type == TypeAny)) { want |= Want.All; hit = true; }
            else if (Eq(name, _instanceFqdn) && (type is TypeSrv or TypeTxt or TypeAny)) { want |= Want.SrvTxt | Want.Addr; hit = true; }
            else if (Eq(name, _hostFqdn) && (type is TypeA or TypeAaaa or TypeAny)) { want |= Want.Addr; hit = true; }
            else if (Eq(name, ServicesMeta) && type == TypePtr) { want |= Want.Meta; hit = true; }
            if (hit && (cls & 0x8000) != 0) unicast = true;
        }
        return (id, want, unicast);
    }

    private static bool Eq(string a, string b) => string.Equals(a.TrimEnd('.'), b.TrimEnd('.'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Builds one response packet (uncompressed names). ttlScale 0 = goodbye.</summary>
    private byte[] BuildResponse(ushort id, IPAddress local, Want want, int ttlScale)
    {
        var o = new List<byte>(512);
        o.AddRange(new byte[] { (byte)(id >> 8), (byte)id, 0x84, 0x00, 0, 0, 0, 0, 0, 0, 0, 0 });
        int count = 0;
        uint T(uint ttl) => ttlScale == 0 ? 0u : ttl;
        if (want.HasFlag(Want.Meta)) { Record(o, ServicesMeta, TypePtr, false, T(4500), Name(_serviceType)); count++; }
        if (want.HasFlag(Want.Ptr)) { Record(o, _serviceType, TypePtr, false, T(4500), Name(_instanceFqdn)); count++; }
        if (want.HasFlag(Want.SrvTxt))
        {
            var srv = new List<byte> { 0, 0, 0, 0, (byte)(_port >> 8), (byte)_port };
            srv.AddRange(Name(_hostFqdn));
            Record(o, _instanceFqdn, TypeSrv, true, T(120), srv.ToArray()); count++;
            Record(o, _instanceFqdn, TypeTxt, true, T(4500), TxtRdata(_txt)); count++;
        }
        if (want.HasFlag(Want.Addr))
        {
            if (local.AddressFamily == AddressFamily.InterNetwork) Record(o, _hostFqdn, TypeA, true, T(120), local.GetAddressBytes());
            else Record(o, _hostFqdn, TypeAaaa, true, T(120), local.GetAddressBytes());
            count++;
        }
        o[6] = (byte)(count >> 8); o[7] = (byte)count;
        return o.ToArray();
    }

    internal static byte[] TxtRdata(IReadOnlyList<KeyValuePair<string, string>> txt)
    {
        var o = new List<byte>();
        foreach (var (k, v) in txt)
        {
            var b = Encoding.UTF8.GetBytes(k + "=" + v);
            if (b.Length > 255) b = b[..255];
            o.Add((byte)b.Length); o.AddRange(b);
        }
        if (o.Count == 0) o.Add(0);
        return o.ToArray();
    }

    private static void Record(List<byte> o, string name, ushort type, bool cacheFlush, uint ttl, byte[] rdata)
    {
        o.AddRange(Name(name));
        o.Add((byte)(type >> 8)); o.Add((byte)type);
        o.Add((byte)(cacheFlush ? 0x80 : 0x00)); o.Add(0x01);
        o.Add((byte)(ttl >> 24)); o.Add((byte)(ttl >> 16)); o.Add((byte)(ttl >> 8)); o.Add((byte)ttl);
        o.Add((byte)(rdata.Length >> 8)); o.Add((byte)rdata.Length);
        o.AddRange(rdata);
    }

    internal static byte[] Name(string fqdn)
    {
        var o = new List<byte>();
        foreach (var label in fqdn.TrimEnd('.').Split('.'))
        {
            var b = Encoding.UTF8.GetBytes(label);
            if (b.Length == 0) continue;
            if (b.Length > 63) b = b[..63];
            o.Add((byte)b.Length); o.AddRange(b);
        }
        o.Add(0);
        return o.ToArray();
    }

    private static string ReadName(ReadOnlySpan<byte> p, ref int off)
    {
        var labels = new List<string>();
        int pos = off; bool jumped = false; int guard = 0;
        while (pos < p.Length && guard++ < 128)
        {
            int len = p[pos];
            if (len == 0) { pos++; break; }
            if ((len & 0xC0) == 0xC0)
            {
                if (pos + 1 >= p.Length) { pos = p.Length; break; }
                int ptr = (len & 0x3F) << 8 | p[pos + 1];
                if (!jumped) off = pos + 2;
                jumped = true; pos = ptr; continue;
            }
            pos++;
            if (pos + len > p.Length) { pos = p.Length; break; }
            labels.Add(Encoding.UTF8.GetString(p.Slice(pos, len)));
            pos += len;
        }
        if (!jumped) off = pos;
        return string.Join(".", labels);
    }

    public void Dispose()
    {
        if (_cts == null) return;
        try { AnnounceAll(ttlScale: 0); } catch { } // goodbye packets
        _cts.Cancel();
        foreach (var s in _socks) { try { s.Sock.Dispose(); } catch { } }
        _socks.Clear();
        _cts = null;
    }
}
