using System.Net.Security;
using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace IToriBridge.Core;

public sealed record BatteryInfo(int Percent, bool IsCharging, bool ExternalConnected, DateTime UpdatedUtc);

public sealed record LockdownDeviceInfo(string Udid, string DeviceName, string ProductType);

/// <summary>
/// Minimal lockdownd client (TCP 62078, big-endian length + XML plist).
/// Reads battery only. Failures are silent and never touch mirroring, touch, or keyboard.
/// </summary>
public static class LockdownClient
{
    public const int LockdownPort = 62078;
    private const int TimeoutMs = 2000;

    public static async Task<LockdownDeviceInfo?> QueryIdentityAsync(Stream stream, CancellationToken ct)
    {
        var udid = await GetStringAsync(stream, null, "UniqueDeviceID", ct);
        var name = await GetStringAsync(stream, null, "DeviceName", ct);
        var product = await GetStringAsync(stream, null, "ProductType", ct);
        if (string.IsNullOrWhiteSpace(udid) && string.IsNullOrWhiteSpace(name)) return null;
        return new LockdownDeviceInfo(udid ?? "", name ?? "", product ?? "");
    }

    public static async Task<BatteryInfo?> ReadBatteryAsync(Stream plain, PairRecord pair, CancellationToken ct)
    {
        var start = new Dictionary<string, object>
        {
            ["Label"] = "iToriBridge",
            ["Request"] = "StartSession",
            ["HostID"] = pair.HostId,
            ["SystemBUID"] = pair.SystemBuid,
        };
        await WritePlistAsync(plain, start, ct);
        var started = await ReadPlistAsync(plain, ct);
        if (started == null) return null;
        if (started.TryGetValue("Error", out var err) && err is string es && es.Length > 0) return null;
        bool ssl = started.TryGetValue("EnableSessionSSL", out var en) && en is true;
        Stream session = plain;
        SslStream? tls = null;
        if (ssl)
        {
            var cert = LoadClientCertificate(pair.HostCertificate, pair.HostPrivateKey);
            if (cert == null) return null;
            tls = new SslStream(plain, leaveInnerStreamOpen: true, (_, _, _, _) => true);
            using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
            t.CancelAfter(TimeoutMs);
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = "lockdownd",
                ClientCertificates = new X509CertificateCollection { cert },
                EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls11 | SslProtocols.Tls,
                CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
            }, t.Token);
            session = tls;
        }
        try
        {
            var cap = await GetValueAsync(session, "com.apple.mobile.battery", "BatteryCurrentCapacity", ct);
            var charging = await GetValueAsync(session, "com.apple.mobile.battery", "BatteryIsCharging", ct);
            var external = await GetValueAsync(session, "com.apple.mobile.battery", "ExternalConnected", ct);
            if (cap == null) return null;
            int pct = Convert.ToInt32(cap);
            if (pct < 0 || pct > 100) return null;
            bool isCharging = charging is true || (charging is long cl && cl != 0);
            bool ext = external is true || (external is long el && el != 0);
            return new BatteryInfo(pct, isCharging, ext, DateTime.UtcNow);
        }
        finally
        {
            try
            {
                await WritePlistAsync(session, new Dictionary<string, object>
                {
                    ["Label"] = "iToriBridge",
                    ["Request"] = "StopSession",
                    ["SessionID"] = started.GetValueOrDefault("SessionID") as string ?? "",
                }, ct);
            }
            catch { }
            tls?.Dispose();
        }
    }

    public static async Task<Stream?> OpenTcpAsync(string host, CancellationToken ct)
    {
        var sock = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
        t.CancelAfter(TimeoutMs);
        try
        {
            await sock.ConnectAsync(host, LockdownPort, t.Token);
            return new NetworkStream(sock, ownsSocket: true);
        }
        catch
        {
            sock.Dispose();
            return null;
        }
    }

    private static async Task<string?> GetStringAsync(Stream s, string? domain, string key, CancellationToken ct)
    {
        var v = await GetValueAsync(s, domain, key, ct);
        return v as string;
    }

    private static async Task<object?> GetValueAsync(Stream s, string? domain, string key, CancellationToken ct)
    {
        var req = new Dictionary<string, object>
        {
            ["Label"] = "iToriBridge",
            ["Request"] = "GetValue",
            ["Key"] = key,
        };
        if (!string.IsNullOrEmpty(domain)) req["Domain"] = domain;
        await WritePlistAsync(s, req, ct);
        var reply = await ReadPlistAsync(s, ct);
        if (reply == null) return null;
        if (reply.TryGetValue("Error", out var err) && err is string es && es.Length > 0) return null;
        return reply.GetValueOrDefault("Value");
    }

    public static async Task WritePlistAsync(Stream s, Dictionary<string, object> msg, CancellationToken ct)
    {
        var body = Encoding.UTF8.GetBytes(Plist.Write(msg));
        var hdr = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(hdr, body.Length);
        using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
        t.CancelAfter(TimeoutMs);
        await s.WriteAsync(hdr, t.Token);
        await s.WriteAsync(body, t.Token);
        await s.FlushAsync(t.Token);
    }

    public static async Task<Dictionary<string, object?>?> ReadPlistAsync(Stream s, CancellationToken ct)
    {
        using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
        t.CancelAfter(TimeoutMs);
        var hdr = new byte[4];
        await ReadExactAsync(s, hdr, t.Token);
        int len = BinaryPrimitives.ReadInt32BigEndian(hdr);
        if (len <= 0 || len > 4 * 1024 * 1024) return null;
        var body = new byte[len];
        await ReadExactAsync(s, body, t.Token);
        return Plist.Read(Encoding.UTF8.GetString(body)) as Dictionary<string, object?>;
    }

    private static async Task ReadExactAsync(Stream s, Memory<byte> buf, CancellationToken ct)
    {
        int got = 0;
        while (got < buf.Length)
        {
            int n = await s.ReadAsync(buf[got..], ct);
            if (n <= 0) throw new IOException("lockdown closed");
            got += n;
        }
    }

    private static X509Certificate2? LoadClientCertificate(byte[] certPem, byte[] keyPem)
    {
        try
        {
            var certText = Encoding.UTF8.GetString(certPem);
            var keyText = Encoding.UTF8.GetString(keyPem);
            using var tmp = X509Certificate2.CreateFromPem(certText, keyText);
            return new X509Certificate2(tmp.Export(X509ContentType.Pfx));
        }
        catch { return null; }
    }
}

public sealed class PairRecord
{
    public string HostId { get; init; } = "";
    public string SystemBuid { get; init; } = "";
    public byte[] HostCertificate { get; init; } = Array.Empty<byte>();
    public byte[] HostPrivateKey { get; init; } = Array.Empty<byte>();

    public static PairRecord? Parse(byte[] plistBytes)
    {
        try
        {
            if (Plist.Read(Encoding.UTF8.GetString(plistBytes)) is not Dictionary<string, object?> d) return null;
            var host = d.GetValueOrDefault("HostID") as string ?? "";
            var buid = d.GetValueOrDefault("SystemBUID") as string ?? "";
            var cert = d.GetValueOrDefault("HostCertificate") as byte[] ?? Array.Empty<byte>();
            var key = d.GetValueOrDefault("HostPrivateKey") as byte[] ?? Array.Empty<byte>();
            if (host.Length == 0 || cert.Length == 0 || key.Length == 0) return null;
            return new PairRecord { HostId = host, SystemBuid = buid, HostCertificate = cert, HostPrivateKey = key };
        }
        catch { return null; }
    }

    public static PairRecord? LoadFromDisk(string udid)
    {
        try
        {
            var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Apple", "Lockdown", udid + ".plist");
            if (!File.Exists(path)) return null;
            return Parse(File.ReadAllBytes(path));
        }
        catch { return null; }
    }
}
