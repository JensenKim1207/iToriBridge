using System.IO;
using System.Text.Json;

namespace IToriBridge.Core;

public sealed class AppSettings
{
    public int Port { get; set; } = BridgeDefaults.Port;
    public string? BindAddress { get; set; }
    public string? TargetAddress { get; set; }
    public int TargetPort { get; set; } = BridgeDefaults.Port;
    /// <summary>false = Auto (USB → Wi-Fi, IP and port found automatically). true = use TargetAddress:TargetPort.</summary>
    public bool SubPhoneManual { get; set; }
    /// <summary>Remote Pairing identifier of the sub-phone, learned automatically (picks the right iPhone when several are on Wi-Fi).</summary>
    public string? SubPhoneId { get; set; }
    /// <summary>Last Remote Pairing port the sub-phone answered on (iOS picks it dynamically).</summary>
    public int LastSubPort { get; set; }
    public AppLanguage? Language { get; set; }
    public bool AutoStart { get; set; }
    public bool StartMinimized { get; set; }
    public bool CloseToTray { get; set; } = true;
    public bool MiniTopmost { get; set; } = true;
    public string? ServerUrl { get; set; }
    /// <summary>v2.0: live screen preview in the PC window (on by default).</summary>
    public bool PreviewOn { get; set; } = true;
    /// <summary>v2.0: false = one phone large, true = all phones in a grid.</summary>
    public bool GridView { get; set; }
    /// <summary>v2.0: device id shown in the single view.</summary>
    public string? SelectedPhone { get; set; }
    /// <summary>v2.0: Pairable Host model string advertised to sub-iPhones.</summary>
    public string? PairingModel { get; set; }
    /// <summary>v2.0: preview screenshot interval in ms (PNG fallback).</summary>
    public int PreviewIntervalMs { get; set; } = 900;
    /// <summary>v2.1.1: GitHub release tag skipped by user in auto-update popup.</summary>
    public string? SkippedUpdateVersion { get; set; }

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iToriBridge");
    private static string FilePath => Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
        }
        catch { /* a broken file falls back to defaults */ }
        return new AppSettings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, FilePath, true);
    }
}

public static class BridgeDefaults
{
    public const int Port = 49152;
    public const int MaxConnections = 32;
    public const string AppVersion = "2.1.1";
    /// <summary>Production iToriBridge server (Vercel, deployed 2026-12-17).</summary>
    public const string ServerUrl = "https://itoribridge.vercel.app";
}
