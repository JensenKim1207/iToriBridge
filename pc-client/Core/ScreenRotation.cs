namespace IToriBridge.Core;

/// <summary>
/// How far (clockwise degrees) the PC preview must turn a decoded frame so the phone screen is upright.
///
/// The sub-iPhone HEVC stream is encoded in the panel's native portrait orientation; when the phone (or a
/// landscape-only game) is sideways, the picture arrives rotated inside a portrait frame. The engine reports the
/// device orientation (1 portrait, 2 portraitUpsideDown, 3 landscapeLeft, 4 landscapeRight). Same convention as
/// pymobiledevice3's viewer and DeviceHub's coordinate mapper:
///   landscapeLeft  = device tilted 90° CCW (home edge on the right) → content is turned CW in the buffer → turn -90°.
///   landscapeRight = device tilted 90° CW  (home edge on the left)  → content is turned CCW in the buffer → turn +90°.
///   portraitUpsideDown → turn 180°.
/// Touch: the universal-HID touchscreen takes native-portrait digitizer coordinates. The preview turns the Image with a
/// LayoutTransform, and WPF maps mouse positions back through that transform, so GetPosition(image) is already in the
/// unrotated frame (= native portrait) space and needs no extra mapping.
/// </summary>
public static class ScreenRotation
{
    public const uint Portrait = 1, PortraitUpsideDown = 2, LandscapeLeft = 3, LandscapeRight = 4;

    /// <summary>
    /// Clockwise degrees for the preview. frameWidth/frameHeight are the decoded frame size: if the frame is already
    /// landscape (w &gt; h) while the device's native panel is portrait, iOS re-rendered the buffer upright, so it is not
    /// turned again.
    /// </summary>
    public static int ClockwiseDegrees(uint orientation, int frameWidth, int frameHeight)
    {
        // Landscape buffer = iOS already rendered the content upright in landscape → never turn it again.
        if (frameWidth > frameHeight) return 0;
        return orientation switch
        {
            PortraitUpsideDown => 180,
            LandscapeLeft => -90,
            LandscapeRight => 90,
            _ => 0,
        };
    }

    /// <summary>
    /// Maps a point on the upright (displayed) picture, normalized 0..1, back to native-portrait buffer coordinates
    /// (the space universal-HID expects). Only needed if the mouse position is taken in displayed space.
    /// </summary>
    public static (double X, double Y) DisplayedToNative(int clockwiseDegrees, double dx, double dy)
    {
        int d = ((clockwiseDegrees % 360) + 360) % 360;
        return d switch
        {
            90 => (dy, 1 - dx),        // landscapeRight
            180 => (1 - dx, 1 - dy),   // portraitUpsideDown
            270 => (1 - dy, dx),       // landscapeLeft (-90)
            _ => (dx, dy),
        };
    }

    /// <summary>「가로 보기」 click cycle: 0 (automatic) → -90 (CCW, fixes clockwise-sideways games) → +90 (opposite landscape) → 0.</summary>
    public static int NextManualDegrees(int current) => current switch { 0 => -90, -90 => 90, _ => 0 };

    /// <summary>Localization key for the current manual override button label = what the next click does.</summary>
    public static string ManualButtonLabelKey(int current) => current switch { -90 => "RotateLandscapeOpp", 90 => "RotatePortrait", _ => "RotateLandscape" };

    /// <summary>Localized button label for the current manual override = what the next click does.</summary>
    public static string ManualButtonLabel(int current) => Loc.T(ManualButtonLabelKey(current));
}
