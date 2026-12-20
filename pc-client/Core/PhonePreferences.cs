namespace IToriBridge.Core;

/// <summary>Per-phone transport preference (persisted in settings.json, never touching pairings.bin).</summary>
public enum PhoneTransportPref
{
    AutoUsbFirst = 0,
    UsbOnly = 1,
    WifiOnly = 2,
}

/// <summary>Per-phone runtime performance profile (persisted in settings.json).</summary>
public enum PhonePerfMode
{
    Performance = 0,
    Speed = 1,
    Stability = 2,
}

/// <summary>Persisted per-phone preferences keyed by PairedPhone.WireId in AppSettings.PhonePrefs.</summary>
public sealed class PhoneDevicePrefs
{
    public PhoneTransportPref Transport { get; set; } = PhoneTransportPref.AutoUsbFirst;
    public PhonePerfMode Mode { get; set; } = PhonePerfMode.Performance;

    public PhoneDevicePrefs Clone() => new() { Transport = Transport, Mode = Mode };
}

/// <summary>Concrete runtime parameters derived from PhonePerfMode.</summary>
public sealed record PhonePerfProfile(
    PhonePerfMode Mode,
    int PreviewMaxDim,
    int PreviewMinFrameIntervalMs,
    int PreviewMaxQueueFrames,
    int ScreenshotIntervalMs,
    int JpegMaxWidth,
    int JpegQuality,
    int ViewerMaxQueuedFrames,
    int ViewerLiveBacklogFrames,
    int ViewerLiveBacklogMs,
    int ResyncMinIntervalMs,
    int ReconnectInitialBackoffMs,
    int ReconnectMaxBackoffMs)
{
    public static readonly PhonePerfProfile Performance = new(
        Mode: PhonePerfMode.Performance,
        PreviewMaxDim: 1080,
        PreviewMinFrameIntervalMs: 0,
        PreviewMaxQueueFrames: 420,
        ScreenshotIntervalMs: 900,
        JpegMaxWidth: 1080,
        JpegQuality: 78,
        ViewerMaxQueuedFrames: 512,
        ViewerLiveBacklogFrames: 48,
        ViewerLiveBacklogMs: 2000,
        ResyncMinIntervalMs: 8000,
        ReconnectInitialBackoffMs: 2000,
        ReconnectMaxBackoffMs: 30000);

    public static readonly PhonePerfProfile Speed = new(
        Mode: PhonePerfMode.Speed,
        PreviewMaxDim: 720,
        PreviewMinFrameIntervalMs: 0,
        PreviewMaxQueueFrames: 6,
        ScreenshotIntervalMs: 500,
        JpegMaxWidth: 720,
        JpegQuality: 55,
        ViewerMaxQueuedFrames: 384,
        ViewerLiveBacklogFrames: 12,
        ViewerLiveBacklogMs: 250,
        ResyncMinIntervalMs: 4000,
        ReconnectInitialBackoffMs: 1000,
        ReconnectMaxBackoffMs: 10000);

    public static readonly PhonePerfProfile Stability = new(
        Mode: PhonePerfMode.Stability,
        PreviewMaxDim: 640,
        PreviewMinFrameIntervalMs: 55,
        PreviewMaxQueueFrames: 420,
        ScreenshotIntervalMs: 1500,
        JpegMaxWidth: 640,
        JpegQuality: 50,
        ViewerMaxQueuedFrames: 512,
        ViewerLiveBacklogFrames: 72,
        ViewerLiveBacklogMs: 2500,
        ResyncMinIntervalMs: 15000,
        ReconnectInitialBackoffMs: 3500,
        ReconnectMaxBackoffMs: 45000);

    public static PhonePerfProfile For(PhonePerfMode mode) => mode switch
    {
        PhonePerfMode.Speed => Speed,
        PhonePerfMode.Stability => Stability,
        _ => Performance,
    };
}

/// <summary>Pure transport candidate filtering and switch-decision helpers (unit-tested directly).</summary>
public static class TransportSelection
{
    public static T? SelectCandidate<T>(IEnumerable<T> candidates, Func<T, bool> isUsb, PhoneTransportPref pref)
    {
        if (candidates == null) return default;
        return pref switch
        {
            PhoneTransportPref.UsbOnly => candidates.FirstOrDefault(isUsb),
            PhoneTransportPref.WifiOnly => candidates.FirstOrDefault(c => !isUsb(c)),
            _ => candidates.OrderByDescending(isUsb).FirstOrDefault(),
        };
    }

    public static bool MatchesPreference(bool isUsb, PhoneTransportPref pref) => pref switch
    {
        PhoneTransportPref.UsbOnly => isUsb,
        PhoneTransportPref.WifiOnly => !isUsb,
        _ => true,
    };

    /// <summary>
    /// Decides whether an active PhoneLink connected on (currentIsUsb, currentEndpoint) should immediately
    /// reconnect to switch transport/endpoint based on newly discovered (hasNext, nextIsUsb, nextEndpoint) and pref.
    /// </summary>
    public static bool ShouldSwitch(
        bool currentIsUsb,
        string currentEndpoint,
        bool hasNext,
        bool nextIsUsb,
        string nextEndpoint,
        PhoneTransportPref pref)
    {
        // Current transport violates the user's explicit preference (e.g. switched to UsbOnly while on Wi-Fi)
        if (!MatchesPreference(currentIsUsb, pref)) return true;
        if (!hasNext) return false;
        // AutoUsbFirst: upgrade Wi-Fi -> USB immediately as soon as USB appears
        if (pref == PhoneTransportPref.AutoUsbFirst && !currentIsUsb && nextIsUsb) return true;
        // Transport changed or endpoint changed while matching preference
        if (currentIsUsb != nextIsUsb) return true;
        if (!string.Equals(currentEndpoint, nextEndpoint, StringComparison.Ordinal)) return true;
        return false;
    }
}
