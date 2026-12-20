using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;

namespace IToriBridge.Core;

public enum RelayEventKind { Connected, Closed, UpstreamFailed }
public sealed record RelayEvent(RelayEventKind Kind, string Peer, long Milliseconds, DateTime At, string Path = "");

/// <summary>
/// Transparent TCP relay: main phone → this PC (one auto-chosen IP:port) → sub-phone over the active path
/// (USB usbmuxd tunnel, USB network, or Wi-Fi). Bytes are forwarded unchanged, so the Remote Pairing TLS session is end to end.
/// </summary>
public sealed class RelayEngine
{
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private int _active;
    public event Action<RelayEvent>? Event;
    public bool Running => _listener != null;
    public int ActiveConnections => _active;
    public IPEndPoint? ListenEndPoint { get; private set; }
    /// <summary>v2.0: handler for connections that start with "ITB3" (null = refuse with BRIDGE_STOPPED).</summary>
    public Func<NetworkStream, int, string, CancellationToken, Task>? Itb3Handler { get; set; }

    public void Start(IPAddress bind, int port, Func<CancellationToken, Task<(Stream Stream, string Path)>> upstream)
        => Start(bind, port, (_, ct) => upstream(ct));

    /// <summary>
    /// Starts the relay. <paramref name="upstream"/> opens the sub-iPhone: null = the Remote Pairing port (step 1),
    /// a port number = the secure-tunnel listener port the phone just created (step 2, asked for with the ITB2 header).
    /// </summary>
    public void Start(IPAddress bind, int port, Func<int?, CancellationToken, Task<(Stream Stream, string Path)>> upstream)
    {
        if (Running) return;
        BindGuard.Validate(bind); // never 0.0.0.0 / :: — one local IPv4 only
        if (port is < 1024 or > 65535) throw new ArgumentOutOfRangeException(nameof(port), Loc.T("ErrPort"));

        var listener = new TcpListener(new IPEndPoint(bind, port));
        listener.Server.ExclusiveAddressUse = true;
        try { listener.Start(16); }
        catch (SocketException e) when (e.SocketErrorCode == SocketError.AddressAlreadyInUse) { throw new InvalidOperationException(Loc.F("ErrPortInUse", port)); }
        _listener = listener;
        ListenEndPoint = new IPEndPoint(bind, port);
        _cts = new CancellationTokenSource();
        _ = AcceptLoopAsync(listener, upstream, _cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        try { _listener?.Stop(); } catch { }
        _listener = null;
        _cts = null;
        ListenEndPoint = null;
    }

    private async Task AcceptLoopAsync(TcpListener listener, Func<int?, CancellationToken, Task<(Stream, string)>> upstream, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(ct); }
            catch { break; }
            if (Interlocked.Increment(ref _active) > BridgeDefaults.MaxConnections)
            {
                Interlocked.Decrement(ref _active);
                client.Dispose();
                continue;
            }
            _ = HandleAsync(client, upstream, ct);
        }
    }

    // ITB2 one-port tunnel header: "ITB2" + version 0x00 0x01 + big-endian target port on the sub-iPhone.
    private static readonly byte[] Itb2Magic = { 0x49, 0x54, 0x42, 0x32, 0x00, 0x01 };
    private static readonly byte[] Itb2Ok = { 0x49, 0x54, 0x42, 0x32, 0x4F, 0x4B };  // "ITB2OK"
    private static readonly byte[] Itb2Err = { 0x49, 0x54, 0x42, 0x32, 0x45, 0x52 }; // "ITB2ER"
    private const int FirstByteWaitMs = 200;
    private const int HeaderWaitMs = 1000;

    /// <summary>Waits up to <paramref name="waitMs"/> for bytes and reads at most <paramref name="max"/> of them (0 = none in time, -1 = closed).</summary>
    private static async Task<int> ReadSomeAsync(Socket sock, byte[] buf, int offset, int max, int waitMs, CancellationToken ct)
    {
        var deadline = Environment.TickCount64 + waitMs;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var left = deadline - Environment.TickCount64;
            if (left <= 0) return 0;
            bool readable = await Task.Run(() => sock.Poll((int)Math.Min(left, 50) * 1000, SelectMode.SelectRead), ct).ConfigureAwait(false);
            if (!readable) continue;
            if (sock.Available == 0) return -1; // readable with nothing to read = peer closed
            return sock.Receive(buf, offset, Math.Min(max, sock.Available), SocketFlags.None);
        }
    }

    private async Task HandleAsync(TcpClient client, Func<int?, CancellationToken, Task<(Stream, string)>> upstream, CancellationToken ct)
    {
        var peer = (client.Client.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? "?";
        using var link = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            using (client)
            {
                client.NoDelay = true;
                var sw = Stopwatch.StartNew();
                var a = client.GetStream();

                // Peek at the first bytes: Remote Pairing starts with "RPPairing", the step-2 bridge request with "ITB2".
                var head = new byte[8];
                int got = await ReadSomeAsync(client.Client, head, 0, 1, FirstByteWaitMs, ct);
                if (got < 0) return;
                int? target = null;
                if (got == 1 && head[0] == Itb2Magic[0])
                {
                    var until = Environment.TickCount64 + HeaderWaitMs;
                    while (got < 8)
                    {
                        bool itb2 = head.AsSpan(0, Math.Min(got, 6)).SequenceEqual(Itb2Magic.AsSpan(0, Math.Min(got, 6)));
                        bool itb3 = head.AsSpan(0, Math.Min(got, 4)).SequenceEqual(Itb3.Magic.AsSpan(0, Math.Min(got, 4)));
                        if (!itb2 && !itb3) break;
                        var left = (int)(until - Environment.TickCount64);
                        if (left <= 0) break;
                        int n = await ReadSomeAsync(client.Client, head, got, 8 - got, left, ct);
                        if (n < 0) return;
                        if (n == 0) break;
                        got += n;
                    }
                    if (got == 8 && Itb3.TryParseHelloHeader(head, out int itb3Len))
                    {
                        // v2.0 authenticated live stream on the same port (see ITB3_SPEC.md).
                        var h3 = Itb3Handler;
                        if (h3 == null) { try { await a.WriteAsync(Itb3.EncodeReject("BRIDGE_STOPPED", TokenValidator.Message("BRIDGE_STOPPED")), ct); } catch { } return; }
                        Event?.Invoke(new RelayEvent(RelayEventKind.Connected, peer, Math.Max(1, sw.ElapsedMilliseconds), DateTime.Now, "ITB3"));
                        await h3(a, itb3Len, peer, ct);
                        Event?.Invoke(new RelayEvent(RelayEventKind.Closed, peer, 0, DateTime.Now, "ITB3"));
                        return;
                    }
                    if (got == 8 && head.AsSpan(0, 6).SequenceEqual(Itb2Magic))
                    {
                        int p = (head[6] << 8) | head[7];
                        if (p > 0) target = p;
                    }
                }

                Stream b;
                string path;
                try { (b, path) = await upstream(target, ct); }
                catch
                {
                    if (target != null) { try { await a.WriteAsync(Itb2Err, ct); } catch { } }
                    Event?.Invoke(new RelayEvent(RelayEventKind.UpstreamFailed, peer, sw.ElapsedMilliseconds, DateTime.Now));
                    return;
                }
                using (b)
                {
                    if (b is NetworkStream nsUp) { try { nsUp.Socket.NoDelay = true; } catch { } }
                    if (target != null) await a.WriteAsync(Itb2Ok, ct);
                    else if (got > 0) await b.WriteAsync(head.AsMemory(0, got), ct); // replay the peeked bytes first
                    Event?.Invoke(new RelayEvent(RelayEventKind.Connected, peer, Math.Max(1, sw.ElapsedMilliseconds), DateTime.Now, target != null ? path + " (tunnel)" : path));
                    var up = PumpAsync(a, b, link.Token);
                    var down = PumpAsync(b, a, link.Token);
                    await Task.WhenAny(up, down);
                    link.Cancel();
                    try { await Task.WhenAll(up, down); } catch { }
                }
                Event?.Invoke(new RelayEvent(RelayEventKind.Closed, peer, 0, DateTime.Now, path));
            }
        }
        catch { }
        finally { Interlocked.Decrement(ref _active); }
    }

    private static async Task PumpAsync(Stream from, Stream to, CancellationToken ct)
    {
        // One pooled 64 KB buffer per direction; bytes are written as soon as they arrive (NoDelay on both sockets, no extra Flush:
        // NetworkStream writes go straight to the socket, so FlushAsync only added an await per chunk).
        var buf = System.Buffers.ArrayPool<byte>.Shared.Rent(64 * 1024);
        try
        {
            int n;
            var mem = buf.AsMemory(0, 64 * 1024);
            while ((n = await from.ReadAsync(mem, ct).ConfigureAwait(false)) > 0)
                await to.WriteAsync(mem[..n], ct).ConfigureAwait(false);
            if (to is not NetworkStream) await to.FlushAsync(ct).ConfigureAwait(false);
        }
        catch { }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(buf);
            try { if (to is NetworkStream ns) ns.Socket.Shutdown(SocketShutdown.Send); } catch { }
        }
    }
}
