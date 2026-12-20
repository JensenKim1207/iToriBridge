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
    /// <summary>v2.1.2: Per-phone transport & performance mode preferences keyed by PairedPhone.WireId (stored in settings.json; pairings.bin untouched).</summary>
    public Dictionary<string, PhoneDevicePrefs> PhonePrefs { get; set; } = new(StringComparer.Ordinal);

    public PhoneDevicePrefs GetPhonePrefs(string wireId)
    {
        if (string.IsNullOrEmpty(wireId)) return new PhoneDevicePrefs();
        PhonePrefs ??= new Dictionary<string, PhoneDevicePrefs>(StringComparer.Ordinal);
        return PhonePrefs.TryGetValue(wireId, out var p) && p != null ? p.Clone() : new PhoneDevicePrefs();
    }

    public PhoneDevicePrefs SetPhonePrefs(string wireId, PhoneTransportPref? transport = null, PhonePerfMode? mode = null)
    {
        PhonePrefs ??= new Dictionary<string, PhoneDevicePrefs>(StringComparer.Ordinal);
        if (!PhonePrefs.TryGetValue(wireId, out var p) || p == null)
        {
            p = new PhoneDevicePrefs();
            PhonePrefs[wireId] = p;
        }
        if (transport.HasValue) p.Transport = transport.Value;
        if (mode.HasValue) p.Mode = mode.Value;
        return p.Clone();
    }

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "iToriBridge");
    private static string FilePath => Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static AppSettings Load() => LoadFrom(FilePath);

    public static AppSettings LoadFrom(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new AppSettings();
                loaded.PhonePrefs ??= new Dictionary<string, PhoneDevicePrefs>(StringComparer.Ordinal);
                return loaded;
            }
        }
        catch { /* a broken file falls back to defaults */ }
        return new AppSettings();
    }

    public void Save() => SaveTo(FilePath);

    public void SaveTo(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, path, true);
    }
}

public static class BridgeDefaults
{
    public const int Port = 49152;
    public const int MaxConnections = 32;
    public const string AppVersion = "2.1.2";
    /// <summary>Production iToriBridge server (Vercel, deployed 2026-12-17).</summary>
    public const string ServerUrl = "https://itoribridge.vercel.app";
}
