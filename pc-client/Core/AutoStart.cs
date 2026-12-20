using Microsoft.Win32;

namespace IToriBridge.Core;

/// <summary>Start with Windows through HKCU\Software\Microsoft\Windows\CurrentVersion\Run (no admin rights).</summary>
public static class AutoStart
{
    private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "iToriBridge";

    public static void Apply(bool enabled)
    {
        using var k = Registry.CurrentUser.OpenSubKey(Key, true) ?? Registry.CurrentUser.CreateSubKey(Key);
        if (enabled && Environment.ProcessPath is string exe) k.SetValue(Name, "\"" + exe + "\" --tray");
        else k.DeleteValue(Name, false);
    }
}
