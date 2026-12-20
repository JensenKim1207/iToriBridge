using System.Management;

namespace IToriBridge.Core;

/// <summary>Finds an Apple device on USB (vendor id 05AC) through WMI. Returns its Windows device name, or null.</summary>
public static class UsbDetector
{
    public static string? FindIphone()
    {
        try
        {
            using var q = new ManagementObjectSearcher("SELECT Name, DeviceID FROM Win32_PnPEntity WHERE DeviceID LIKE 'USB\\\\VID_05AC%'");
            foreach (ManagementObject o in q.Get())
            {
                var name = o["Name"] as string;
                if (!string.IsNullOrWhiteSpace(name) && name.Contains("iPhone", StringComparison.OrdinalIgnoreCase)) return name;
            }
            foreach (ManagementObject o in q.Get())
                if (o["Name"] is string n && n.StartsWith("Apple", StringComparison.OrdinalIgnoreCase)) return n;
        }
        catch { }
        return null;
    }
}
