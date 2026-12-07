using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// Keeps a click point inside a rectangle so screenshot coordinate conversion does not throw.
/// Bounds are exclusive on the right and bottom, so a click on that edge is one pixel
/// outside and is pulled back onto the last pixel.
/// </summary>
public static class ClickPointClamp
{
    /// <summary>
    /// Rounding and the exclusive edge. Farther than this, capture the virtual screen instead.
    /// </summary>
    public const int EdgeSlackPixels = 1;

    public static bool TryClampInside(PixelPoint point, Bounds bounds, out PixelPoint clamped)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            clamped = point;
            return false;
        }

        var maxX = (long)bounds.X + bounds.Width - 1;
        var maxY = (long)bounds.Y + bounds.Height - 1;
        var x = Math.Clamp((long)point.X, bounds.X, maxX);
        var y = Math.Clamp((long)point.Y, bounds.Y, maxY);
        clamped = new PixelPoint((int)x, (int)y);
        return true;
    }

    /// <summary>
    /// 0 when <see cref="Bounds.Contains"/> is true. The exclusive right or bottom edge is 1.
    /// </summary>
    public static int OutsideDistance(PixelPoint point, Bounds bounds)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return int.MaxValue;

        long left = bounds.X;
        long right = (long)bounds.X + bounds.Width;
        long top = bounds.Y;
        long bottom = (long)bounds.Y + bounds.Height;

        long dx = 0;
        if (point.X < left)
            dx = left - point.X;
        else if (point.X >= right)
            dx = point.X - (right - 1);

        long dy = 0;
        if (point.Y < top)
            dy = top - point.Y;
        else if (point.Y >= bottom)
            dy = point.Y - (bottom - 1);

        var distance = Math.Max(dx, dy);
        return distance > int.MaxValue ? int.MaxValue : (int)distance;
    }
}
