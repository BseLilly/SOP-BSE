using SopRecorder.Core.Session;

namespace SopRecorder.Core.Coordinates;

/// <summary>
/// Virtual-screen point to screenshot pixel (SPEC §6, docs/RECORDER.md).
/// </summary>
public static class ScreenshotCoordinates
{
    /// <summary>
    /// Returns <c>virtualScreenPoint - capture origin</c> in physical pixels.
    /// </summary>
    /// <remarks>
    /// Per-monitor v2 hooks already report physical pixels, and the screenshot bitmap
    /// is in that same space, so <paramref name="monitorScale"/> is not multiplied or
    /// divided in. It is the DPI factor stored on the monitor (1, 1.25, 1.5, 2, or any
    /// other positive finite scale). Pass null <paramref name="captureBounds"/> when the
    /// shot is the whole monitor. Monitor origins may be negative (a display left of or
    /// above the primary).
    /// </remarks>
    public static PixelPoint ToScreenshotPixel(
        PixelPoint virtualScreenPoint,
        Bounds monitorBounds,
        double monitorScale,
        Bounds? captureBounds = null)
    {
        if (double.IsNaN(monitorScale) || double.IsInfinity(monitorScale) || monitorScale <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(monitorScale),
                monitorScale,
                "Monitor scale must be a positive finite DPI factor.");
        }

        if (monitorBounds.Width <= 0 || monitorBounds.Height <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(monitorBounds),
                "Monitor bounds must have positive width and height.");
        }

        if (!monitorBounds.Contains(virtualScreenPoint))
        {
            throw new ArgumentOutOfRangeException(
                nameof(virtualScreenPoint),
                "The point is outside the monitor's physical bounds.");
        }

        var origin = captureBounds ?? monitorBounds;
        return new PixelPoint(virtualScreenPoint.X - origin.X, virtualScreenPoint.Y - origin.Y);
    }
}
