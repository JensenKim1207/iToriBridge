using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace IToriBridge.Core;

/// <summary>One iPhone Remote Pairing service found with mDNS: real address and the dynamic port it listens on.</summary>
public sealed record MdnsService(string Instance, string Identifier, string Host, int Port, IReadOnlyList<IPAddress> Addresses, string InterfaceName, bool AppleUsb, IReadOnlyList<string>? AuthTags = null, IReadOnlyDictionary<string, string>? Txt = null);

/// <summary>
/// Pure C# mDNS / DNS-SD browser (RFC 6762/6763). No Bonjour DLL needed.
/// Sends a PTR query for _remotepairing._tcp.local from an ephemeral port on one interface address
/// (the phone answers by unicast), then asks for missing SRV/TXT/A/AAAA records.
/// Also listens on 5353 on that interface when the port can be shared, to catch multicast answers.
/// </summary>
public static class Mdns
{
    public const string RemotePairing = "_remotepairing._tcp.local";
    private static readonly IPAddress Group4 = IPAddress.Parse("224.0.0.251");
    private static readonly IPAddress Group6 = IPAddress.Parse("ff02::fb");
    private const ushort TypeA = 1, TypePtr = 12, TypeTxt = 16, TypeAaaa = 28, TypeSrv = 33;

    public static async Task<List<MdnsService>> BrowseAsync(IEnumerable<NetworkInterface> nics, int waitMs, CancellationToken ct)
    {
        var tasks = new List<Task<List<MdnsService>>>();
        foreach (var nic in nics)
        {
            bool apple = AppleUsbNet.IsAppleUsb(nic);
            IPInterfaceProperties props;
            try { props = nic.GetIPProperties(); } catch { continue; }
            foreach (var ua in props.UnicastAddresses)
            {
                var ip = ua.Address;
                if (ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
                {
                    var b = ip.GetAddressBytes();
                    if (b[0] == 100 && (b[1] & 0xC0) == 64) continue; // Tailscale carries no multicast
                    tasks.Add(BrowseOnAsync(ip, new IPEndPoint(Group4, 5353), nic.Name, apple, waitMs, ct));
                }
                else if (apple && ip.AddressFamily == AddressFamily.InterNetworkV6 && ip.IsIPv6LinkLocal)
                {
                    tasks.Add(BrowseOnAsync(ip, new IPEndPoint(new IPAddress(Group6.GetAddressBytes(), ip.ScopeId), 5353), nic.Name, apple, waitMs, ct));
                }
            }
        }
        if (tasks.Count == 0) return new List<MdnsService>();
        var all = await Task.WhenAll(tasks);
        return all.SelectMany(x => x).ToList();
    }

    private static Socket? TryMulticastListener(IPAddress local, IPAddress group)
    {
        try
        {
            var s = new Socket(local.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            s.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            s.Bind(new IPEndPoint(local, 5353)); // one interface address only, never a wildcard
            if (local.AddressFamily == AddressFamily.InterNetwork)
                s.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(group, local));
            else
                s.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.AddMembership, new IPv6MulticastOption(new IPAddress(group.GetAddressBytes()), local.ScopeId));
            return s;
        }
        catch { return null; }
    }

    private static async Task<List<MdnsService>> BrowseOnAsync(IPAddress local, IPEndPoint group, string nicName, bool apple, int waitMs, CancellationToken ct)
    {
        var cache = new RecordCache(local.AddressFamily == AddressFamily.InterNetworkV6 ? local.ScopeId : 0);
        Socket? sock = null, listen = null;
        try
        {
            sock = new Socket(local.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            sock.Bind(new IPEndPoint(local, 0));
            try
            {
                if (local.AddressFamily == AddressFamily.InterNetwork)
                {
                    sock.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, local.GetAddressBytes());
                    sock.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 255);
                }
                else
                {
                    sock.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.MulticastInterface, (int)local.ScopeId);
                    sock.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.MulticastTimeToLive, 255);
                }
            }
            catch { }
            listen = TryMulticastListener(local, group.Address);

            for (int round = 0; round < 3; round++)
            {
                var qs = new List<(string, ushort)>();
                if (round == 0) qs.Add((RemotePairing, TypePtr));
                else
                {
                    foreach (var inst in cache.Instances())
                    {
                        var srv = cache.Srv(inst);
                        if (srv == null) { qs.Add((inst, TypeSrv)); qs.Add((inst, TypeTxt)); }
                        else if (cache.Addresses(srv.Value.Host).Count == 0)
                        {
                            qs.Add((srv.Value.Host, local.AddressFamily == AddressFamily.InterNetwork ? TypeA : TypeAaaa));
                            if (apple) qs.Add((srv.Value.Host, local.AddressFamily == AddressFamily.InterNetwork ? TypeAaaa : TypeA));
                        }
                    }
                    if (qs.Count == 0) break;
                }
                var packet = BuildQuery(qs);
                await sock.SendToAsync(packet, SocketFlags.None, group, ct);
                int wait = round == 0 ? waitMs : 500;
                var receivers = new List<Task> { ReceiveAsync(sock, cache, wait, ct) };
                if (listen != null) receivers.Add(ReceiveAsync(listen, cache, wait, ct));
                await Task.WhenAll(receivers);
            }
            return cache.Build(nicName, apple);
        }
        catch { return cache.Build(nicName, apple); }
        finally { sock?.Dispose(); listen?.Dispose(); }
    }

    private static async Task ReceiveAsync(Socket s, RecordCache cache, int ms, CancellationToken ct)
    {
        using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
        t.CancelAfter(ms);
        var buf = new byte[9000];
        EndPoint any = s.AddressFamily == AddressFamily.InterNetwork ? new IPEndPoint(IPAddress.Any, 0) : new IPEndPoint(IPAddress.IPv6Any, 0);
        while (!t.IsCancellationRequested)
        {
            try
            {
                var r = await s.ReceiveFromAsync(buf, SocketFlags.None, any, t.Token);
                cache.Parse(buf.AsSpan(0, r.ReceivedBytes), ((IPEndPoint)r.RemoteEndPoint).Address);
            }
            catch (OperationCanceledException) { break; }
            catch (SocketException) { await Task.Delay(20, CancellationToken.None); }
            catch { }
        }
    }

    private static byte[] BuildQuery(List<(string Name, ushort Type)> qs)
    {
        var o = new List<byte>(256) { 0, 0, 0, 0, (byte)(qs.Count >> 8), (byte)qs.Count, 0, 0, 0, 0, 0, 0 };
        foreach (var (name, type) in qs)
        {
            foreach (var label in name.TrimEnd('.').Split('.'))
            {
                var b = Encoding.UTF8.GetBytes(label);
                if (b.Length is 0 or > 63) continue;
                o.Add((byte)b.Length); o.AddRange(b);
            }
            o.Add(0);
            o.Add((byte)(type >> 8)); o.Add((byte)type);
            o.Add(0x80); o.Add(0x01); // QU bit + class IN: ask for a unicast answer
        }
        return o.ToArray();
    }

    private sealed class RecordCache
    {
        private readonly object _lock = new();
        private readonly long _scope;
        private readonly Dictionary<string, HashSet<string>> _ptr = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, (string Host, int Port)> _srv = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Dictionary<string, string>> _txt = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<IPAddress>> _addr = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, IPAddress> _from = new(StringComparer.OrdinalIgnoreCase);

        public RecordCache(long scope) { _scope = scope; }

        public List<string> Instances() { lock (_lock) return _ptr.TryGetValue(RemotePairing, out var h) ? h.ToList() : new List<string>(); }
        public (string Host, int Port)? Srv(string inst) { lock (_lock) return _srv.TryGetValue(inst, out var v) ? v : null; }
        public List<IPAddress> Addresses(string host) { lock (_lock) return _addr.TryGetValue(host, out var v) ? v.ToList() : new List<IPAddress>(); }

        public void Parse(ReadOnlySpan<byte> p, IPAddress from)
        {
            if (p.Length < 12 || (p[2] & 0x80) == 0) return; // responses only
            int qd = p[4] << 8 | p[5];
            int total = (p[6] << 8 | p[7]) + (p[8] << 8 | p[9]) + (p[10] << 8 | p[11]);
            int off = 12;
            lock (_lock)
            {
                for (int i = 0; i < qd; i++) { ReadName(p, ref off); off += 4; if (off > p.Length) return; }
                for (int i = 0; i < total; i++)
                {
                    var name = ReadName(p, ref off);
                    if (off + 10 > p.Length) return;
                    int type = p[off] << 8 | p[off + 1];
                    int rdlen = p[off + 8] << 8 | p[off + 9];
                    off += 10;
                    int rd = off;
                    if (rd + rdlen > p.Length) return;
                    switch (type)
                    {
                        case TypePtr:
                        {
                            int o = rd;
                            var target = ReadName(p, ref o);
                            if (!_ptr.TryGetValue(name, out var set)) _ptr[name] = set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            set.Add(target);
                            if (name.Equals(RemotePairing, StringComparison.OrdinalIgnoreCase)) _from[target] = from;
                            break;
                        }
                        case TypeSrv when rdlen >= 7:
                        {
                            int port = p[rd + 4] << 8 | p[rd + 5];
                            int o = rd + 6;
                            _srv[name] = (ReadName(p, ref o), port);
                            if (!_from.ContainsKey(name)) _from[name] = from;
                            break;
                        }
                        case TypeA when rdlen == 4:
                            Add(name, new IPAddress(p.Slice(rd, 4)));
                            break;
                        case TypeAaaa when rdlen == 16:
                        {
                            var a = new IPAddress(p.Slice(rd, 16));
                            if (a.IsIPv6LinkLocal) a = new IPAddress(a.GetAddressBytes(), from.AddressFamily == AddressFamily.InterNetworkV6 && from.ScopeId != 0 ? from.ScopeId : _scope);
                            Add(name, a);
                            break;
                        }
                        case TypeTxt:
                        {
                            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            int o = rd;
                            while (o < rd + rdlen)
                            {
                                int l = p[o++];
                                if (o + l > rd + rdlen) break;
                                var kv = Encoding.UTF8.GetString(p.Slice(o, l));
                                o += l;
                                int eq = kv.IndexOf('=');
                                if (eq > 0) d[kv[..eq]] = kv[(eq + 1)..];
                            }
                            _txt[name] = d;
                            break;
                        }
                    }
                    off = rd + rdlen;
                }
            }
        }

        /// <summary>
        /// Rotating Remote Pairing auth tags from the TXT record ("authTag", "authTags", "at", "rpAuthTag", ...).
        /// Values may hold several base64 tags separated by commas or spaces. Only base64-looking values are kept.
        /// </summary>
        internal static IReadOnlyList<string> AuthTagsOf(Dictionary<string, string>? txt)
        {
            var tags = new List<string>();
            if (txt == null) return tags;
            foreach (var (k, v) in txt)
            {
                var key = k.Trim();
                bool isTag = key.Equals("at", StringComparison.OrdinalIgnoreCase) || key.Contains("authtag", StringComparison.OrdinalIgnoreCase);
                if (!isTag || string.IsNullOrWhiteSpace(v)) continue;
                foreach (var part in v.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    if (part.Length is > 0 and <= 128 && IsBase64ish(part) && !tags.Contains(part)) tags.Add(part);
            }
            return tags.Take(8).ToList();
        }

        private static bool IsBase64ish(string s)
        {
            int eq = 0;
            foreach (var c in s)
            {
                if (c == '=') { eq++; continue; }
                if (eq > 0) return false;
                if (!(char.IsAsciiLetterOrDigit(c) || c is '+' or '/' or '-' or '_')) return false;
            }
            return eq <= 2;
        }

        private void Add(string host, IPAddress a)
        {
            if (!_addr.TryGetValue(host, out var l)) _addr[host] = l = new List<IPAddress>();
            if (!l.Contains(a)) l.Add(a);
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
                    jumped = true;
                    pos = ptr;
                    continue;
                }
                pos++;
                if (pos + len > p.Length) { pos = p.Length; break; }
                labels.Add(Encoding.UTF8.GetString(p.Slice(pos, len)));
                pos += len;
            }
            if (!jumped) off = pos;
            return string.Join(".", labels);
        }

        public List<MdnsService> Build(string nicName, bool apple)
        {
            var list = new List<MdnsService>();
            lock (_lock)
            {
                if (!_ptr.TryGetValue(RemotePairing, out var insts)) return list;
                foreach (var inst in insts)
                {
                    if (!_srv.TryGetValue(inst, out var s) || s.Port <= 0) continue;
                    var addrs = _addr.TryGetValue(s.Host, out var l) ? new List<IPAddress>(l) : new List<IPAddress>();
                    if (_from.TryGetValue(inst, out var f) && !addrs.Contains(f)) addrs.Add(f);
                    if (addrs.Count == 0) continue;
                    var label = inst.Split('.')[0];
                    _txt.TryGetValue(inst, out var t);
                    var id = t != null && t.TryGetValue("identifier", out var v) && v.Length > 0 ? v : label;
                    list.Add(new MdnsService(label, id, s.Host, s.Port, addrs, nicName, apple, AuthTagsOf(t), t != null ? new Dictionary<string, string>(t, StringComparer.OrdinalIgnoreCase) : null));
                }
            }
            return list;
        }
    }
}

/// <summary>Finds network adapters: the Apple USB Ethernet (NCM) link to a plugged-in iPhone, and ordinary LAN/Wi-Fi adapters.</summary>
public static class AppleUsbNet
{
    public static bool IsAppleUsb(NetworkInterface n)
    {
        var d = (n.Description ?? "") + " " + (n.Name ?? "");
        return d.Contains("Apple Mobile Device Ethernet", StringComparison.OrdinalIgnoreCase)
            || d.Contains("Apple Mobile Device NCM", StringComparison.OrdinalIgnoreCase)
            || (d.Contains("Apple", StringComparison.OrdinalIgnoreCase) && (d.Contains("NCM", StringComparison.OrdinalIgnoreCase) || d.Contains("iPhone", StringComparison.OrdinalIgnoreCase)));
    }

    private static IEnumerable<NetworkInterface> Up()
    {
        NetworkInterface[] all;
        try { all = NetworkInterface.GetAllNetworkInterfaces(); } catch { yield break; }
        foreach (var n in all)
            if (n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback) yield return n;
    }

    /// <summary>Apple USB Ethernet (NCM) adapters that are up: present only while an iPhone is plugged in.</summary>
    public static List<NetworkInterface> Find() => Up().Where(IsAppleUsb).ToList();

    /// <summary>Ordinary LAN/Wi-Fi adapters with a private IPv4 address (Tailscale and Apple USB left out).</summary>
    public static List<NetworkInterface> Lan() => Up().Where(n =>
    {
        if (IsAppleUsb(n) || NetworkInfo.IsTailscaleNic(n)) return false;
        try { return n.GetIPProperties().UnicastAddresses.Any(u => u.Address.AddressFamily == AddressFamily.InterNetwork && NetworkInfo.IsPrivateLan(u.Address)); }
        catch { return false; }
    }).ToList();
}
