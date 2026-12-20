using System.Diagnostics;
using System.Net;
using System.Net.Sockets;

namespace IToriBridge.Core;

public sealed record CheckLine(bool Ok, string Text);

public static class SelfCheck
{
    public static async Task<(bool Ok, long Ms)> ProbeAsync(IPEndPoint target, int timeoutMs = 3000)
    {
        using var s = new Socket(target.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
        using var cts = new CancellationTokenSource(timeoutMs);
        var sw = Stopwatch.StartNew();
        try { await s.ConnectAsync(target, cts.Token); return (true, Math.Max(1, sw.ElapsedMilliseconds)); }
        catch { return (false, 0); }
    }

    public static async Task<List<CheckLine>> RunAsync(RelayEngine relay, SubPhoneLocator locator)
    {
        var lines = new List<CheckLine>();

        // 1. Network this PC opens (chosen automatically, one address only)
        var bindIp = relay.ListenEndPoint?.Address ?? NetworkInfo.AutoBind()?.Address;
        var adapter = bindIp == null ? null : NetworkInfo.List().FirstOrDefault(a => a.Address.Equals(bindIp));
        lines.Add(adapter != null
            ? new CheckLine(true, Loc.F("CheckBind", adapter.Address, adapter.KindLabel))
            : new CheckLine(false, Loc.T("CheckBindNone")));

        // 2. Listening port
        lines.Add(relay.Running && relay.ListenEndPoint != null
            ? new CheckLine(true, Loc.F("CheckListenOk", relay.ListenEndPoint))
            : new CheckLine(false, Loc.T("CheckListenOff")));

        // 3. Active sub-phone path only (no Wi-Fi errors while USB is in use)
        var st = locator.State;
        switch (st.Mode)
        {
            case SubPhoneMode.Usb:
            {
                var (ok, ms) = await locator.ProbeActiveAsync(CancellationToken.None);
                lines.Add(new CheckLine(ok, ok ? Loc.F("CheckUsbOk", st.UsbName ?? "iPhone", st.PathText, ms) : Loc.F("CheckUsbBad", st.UsbName ?? "iPhone")));
                break;
            }
            case SubPhoneMode.WiFi:
            {
                var (ok, ms) = await locator.ProbeActiveAsync(CancellationToken.None);
                lines.Add(new CheckLine(ok, ok ? Loc.F("CheckWifiOk", st.PathText, ms) : Loc.F("CheckWifiBad", st.PathText)));
                if (st.Candidates > 1) lines.Add(new CheckLine(true, Loc.F("SubCandidates", st.Candidates)));
                break;
            }
            case SubPhoneMode.Manual:
            {
                var (ok, ms) = await locator.ProbeActiveAsync(CancellationToken.None);
                lines.Add(new CheckLine(ok, ok ? Loc.F("CheckTargetOk", st.PathText, ms) : Loc.F("CheckTargetBad", st.PathText)));
                break;
            }
            default:
                if (st.UsbPresent) lines.Add(new CheckLine(false, Loc.F("CheckUsbNoRoute", st.UsbName ?? "iPhone")));
                else lines.Add(new CheckLine(false, Loc.T("CheckNotFound")));
                break;
        }
        return lines;
    }
}
