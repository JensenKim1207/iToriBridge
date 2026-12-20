using System.Buffers.Binary;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace IToriBridge.Core;

public sealed record UsbmuxDevice(int DeviceId, string Serial, string ConnectionType);

/// <summary>
/// Client for Apple's usbmuxd (Apple Mobile Device Service on Windows, 127.0.0.1:27015), plist protocol version 1.
/// ListDevices finds iPhones on USB; Connect turns the socket into a raw TCP tunnel to a port on the phone.
/// </summary>
public static class Usbmux
{
    private const int ServicePort = 27015;
    private const int PlistMessage = 8;
    private static int _tag;

    private static Dictionary<string, object> Message(string type) => new()
    {
        ["MessageType"] = type,
        ["ClientVersionString"] = "iToriBridge-" + BridgeDefaults.AppVersion,
        ["ProgName"] = "iToriBridge",
        ["kLibUSBMuxVersion"] = 3,
    };

    private static async Task<Socket> OpenAsync(CancellationToken ct)
    {
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
        t.CancelAfter(1500);
        try { await s.ConnectAsync(new IPEndPoint(IPAddress.Loopback, ServicePort), t.Token); }
        catch { s.Dispose(); throw; }
        return s;
    }

    private static async Task SendAsync(Socket s, Dictionary<string, object> msg, CancellationToken ct)
    {
        var body = Encoding.UTF8.GetBytes(Plist.Write(msg));
        var packet = new byte[16 + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(0), packet.Length);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(4), 1);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(8), PlistMessage);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(12), Interlocked.Increment(ref _tag));
        body.CopyTo(packet, 16);
        int sent = 0;
        while (sent < packet.Length) sent += await s.SendAsync(packet.AsMemory(sent), SocketFlags.None, ct);
    }

    private static async Task ReadExactAsync(Socket s, Memory<byte> buf, CancellationToken ct)
    {
        int got = 0;
        while (got < buf.Length)
        {
            int n = await s.ReceiveAsync(buf[got..], SocketFlags.None, ct);
            if (n <= 0) throw new IOException("usbmuxd closed");
            got += n;
        }
    }

    private static async Task<Dictionary<string, object?>?> ReceiveAsync(Socket s, CancellationToken ct)
    {
        using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
        t.CancelAfter(3000);
        var hdr = new byte[16];
        await ReadExactAsync(s, hdr, t.Token);
        int len = BinaryPrimitives.ReadInt32LittleEndian(hdr);
        if (len < 16 || len > 4 * 1024 * 1024) throw new IOException("bad usbmuxd packet");
        var body = new byte[len - 16];
        await ReadExactAsync(s, body, t.Token);
        return Plist.Read(Encoding.UTF8.GetString(body)) as Dictionary<string, object?>;
    }

    /// <summary>Devices usbmuxd knows about. Empty when the Apple service is not installed or not running.</summary>
    public static async Task<List<UsbmuxDevice>> ListDevicesAsync(CancellationToken ct)
    {
        var list = new List<UsbmuxDevice>();
        try
        {
            using var s = await OpenAsync(ct);
            await SendAsync(s, Message("ListDevices"), ct);
            var reply = await ReceiveAsync(s, ct);
            if (reply?.GetValueOrDefault("DeviceList") is not List<object?> devices) return list;
            foreach (var d in devices.OfType<Dictionary<string, object?>>())
            {
                var props = d.GetValueOrDefault("Properties") as Dictionary<string, object?>;
                var id = Convert.ToInt32(props?.GetValueOrDefault("DeviceID") ?? d.GetValueOrDefault("DeviceID") ?? 0L);
                var serial = props?.GetValueOrDefault("SerialNumber") as string ?? "";
                var type = props?.GetValueOrDefault("ConnectionType") as string ?? "";
                if (id > 0) list.Add(new UsbmuxDevice(id, serial, type));
            }
        }
        catch { }
        return list;
    }

    /// <summary>True if the tunnel has not been closed by the device within waitMs (readable with 0 bytes = EOF/FIN).</summary>
    public static bool TunnelStaysOpen(Socket sock, int waitMs = 250)
    {
        try
        {
            if (!sock.Poll(waitMs * 1000, SelectMode.SelectRead)) return sock.Connected; // nothing happened: still open
            if (sock.Available > 0) return true; // the device sent data: alive
            var b = new byte[1];
            return sock.Receive(b, SocketFlags.Peek) > 0; // readable with no data = closed
        }
        catch { return false; }
    }

    /// <summary>Opens a raw TCP tunnel to port on the device. Returns the connected socket, or null if refused.</summary>
    public static async Task<Socket?> ConnectAsync(int deviceId, int port, CancellationToken ct)
    {
        Socket? s = null;
        try
        {
            s = await OpenAsync(ct);
            var msg = Message("Connect");
            msg["DeviceID"] = deviceId;
            msg["PortNumber"] = ((port & 0xFF) << 8) | ((port >> 8) & 0xFF); // network byte order, as usbmuxd expects
            await SendAsync(s, msg, ct);
            var reply = await ReceiveAsync(s, ct);
            if (reply != null && Convert.ToInt64(reply.GetValueOrDefault("Number") ?? -1L) == 0)
            {
                // Result 0 alone is not proof: on Windows, usbmuxd answers 0 for port 49152 even though
                // iOS Remote Pairing does not listen there, and the tunnel is closed (EOF) within milliseconds.
                // Keep the tunnel only if it is still open after a short wait.
                if (!TunnelStaysOpen(s, 250)) return null;
                var ok = s; s = null;
                return ok;
            }
        }
        catch { }
        finally { s?.Dispose(); }
        return null;
    }
}
