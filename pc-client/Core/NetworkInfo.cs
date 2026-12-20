using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace IToriBridge.Core;

public enum AdapterKind { Ethernet, WiFi, Tailscale, Other }

public sealed record AdapterAddress(IPAddress Address, string AdapterName, AdapterKind Kind)
{
    public string KindLabel => Kind switch
    {
        AdapterKind.Ethernet => Loc.T("AdapterEthernet"),
        AdapterKind.WiFi => Loc.T("AdapterWifi"),
        AdapterKind.Tailscale => Loc.T("AdapterTailscale"),
        _ => Loc.T("AdapterOther"),
    };
    public string Display => Address + " (" + KindLabel + ")";
}

public static class NetworkInfo
{
    /// <summary>IPv4 addresses of adapters that are up. Loopback, link-local and Apple USB (iPhone) adapters are left out.</summary>
    public static List<AdapterAddress> List()
    {
        var list = new List<AdapterAddress>();
        NetworkInterface[] nics;
        try { nics = NetworkInterface.GetAllNetworkInterfaces(); } catch { return list; }
        foreach (var nic in nics)
        {
            if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
            if (AppleUsbNet.IsAppleUsb(nic)) continue;
            foreach (var ua in nic.GetIPProperties().UnicastAddresses)
            {
                var ip = ua.Address;
                if (ip.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ip)) continue;
                var b = ip.GetAddressBytes();
                if (b[0] == 169 && b[1] == 254) continue;
                list.Add(new AdapterAddress(ip, nic.Name, Classify(nic, b)));
            }
        }
        return list.OrderBy(a => a.Kind).ThenBy(a => a.Address.ToString()).ToList();
    }

    /// <summary>
    /// The one address the bridge listens on, chosen automatically:
    /// 1) Tailscale IPv4 (100.64.0.0/10), 2) private LAN/Wi-Fi IPv4 (192.168/16, 10/8, 172.16/12; wired first).
    /// Never a wildcard address.
    /// </summary>
    public static AdapterAddress? AutoBind()
    {
        var list = List();
        return list.FirstOrDefault(a => a.Kind == AdapterKind.Tailscale)
            ?? list.Where(a => IsPrivateLan(a.Address)).OrderBy(a => a.Kind == AdapterKind.Ethernet ? 0 : a.Kind == AdapterKind.WiFi ? 1 : 2).FirstOrDefault();
    }

    public static bool IsPrivateLan(IPAddress ip)
    {
        if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = ip.GetAddressBytes();
        return b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] <= 31);
    }

    public static bool IsTailscaleNic(NetworkInterface nic) =>
        nic.Description.Contains("Tailscale", StringComparison.OrdinalIgnoreCase) || nic.Name.Contains("Tailscale", StringComparison.OrdinalIgnoreCase);

    private static AdapterKind Classify(NetworkInterface nic, byte[] b)
    {
        bool cgnat = b[0] == 100 && (b[1] & 0xC0) == 64;
        if (IsTailscaleNic(nic) || cgnat) return AdapterKind.Tailscale;
        if (nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211) return AdapterKind.WiFi;
        if (nic.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetT) return AdapterKind.Ethernet;
        return AdapterKind.Other;
    }
}
