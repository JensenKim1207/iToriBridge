namespace IToriBridge.Core;

/// <summary>Mouse-wheel notch → vertical touch swipe on the phone screen.</summary>
public static class PhoneWheel
{
    /// <summary>
    /// Touch phases (0 down, 1 move, 2 up) and native-portrait coordinates (0..65535) for one wheel swipe.
    /// Wheel down (notches &lt; 0) moves the finger up so the content scrolls down; wheel up moves the finger down.
    /// Built in displayed (upright) space around the screen centre, then mapped back for the preview rotation.
    /// </summary>
    public static List<(int Phase, ushort X, ushort Y)> Gesture(double notches, int rotationDegrees)
    {
        double dist = Math.Clamp(Math.Abs(notches) * 0.12, 0.06, 0.45);
        double dir = notches < 0 ? -1 : 1;
        double y0 = 0.5 - dir * dist / 2, y1 = 0.5 + dir * dist / 2;
        const int steps = 6;
        var list = new List<(int, ushort, ushort)>();
        for (int i = 0; i <= steps; i++)
        {
            double dy = y0 + (y1 - y0) * i / steps;
            var (nx, ny) = ScreenRotation.DisplayedToNative(rotationDegrees, 0.5, dy);
            list.Add((i == 0 ? 0 : 1, (ushort)Math.Round(nx * 65535), (ushort)Math.Round(ny * 65535)));
        }
        var last = list[^1];
        list.Add((2, last.Item2, last.Item3));
        return list;
    }
}
