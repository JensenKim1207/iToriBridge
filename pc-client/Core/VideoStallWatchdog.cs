namespace IToriBridge.Core;

/// <summary>
/// Detects a live HEVC stream that stopped delivering frames while the session still says Streaming.
/// A static iPhone screen can also send no frames for minutes, so recovery uses backoff
/// 15s, 30s, 60s after the first attempt instead of restarting every few seconds.
/// </summary>
public sealed class VideoStallWatchdog
{
    public const int StallMs = 5000;
    private int _attempts;
    private long _lastRecoverAt = long.MinValue / 4;

    public int Attempts => _attempts;

    public void NoteFrame()
    {
        _attempts = 0;
    }

    public int CooldownMs(int profileMinResyncMs)
    {
        int floor = Math.Max(profileMinResyncMs, 15000);
        if (_attempts <= 1) return floor;
        if (_attempts == 2) return Math.Max(floor, 30000);
        return Math.Max(floor, 60000);
    }

    /// <summary>Returns true once when a recovery resync should run.</summary>
    public bool ShouldRecover(long nowMs, long lastFrameMs, bool streaming, bool hevc, int profileMinResyncMs)
    {
        if (!streaming || !hevc) return false;
        if (nowMs - lastFrameMs < StallMs) return false;
        if (nowMs - _lastRecoverAt < CooldownMs(profileMinResyncMs)) return false;
        _lastRecoverAt = nowMs;
        _attempts++;
        return true;
    }
}
