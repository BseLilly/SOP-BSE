using System.Text.Json.Serialization;

namespace SopRecorder.Core.Session;

/// <summary>
/// A rectangle in physical pixels, JSON <c>[x, y, width, height]</c>.
/// </summary>
/// <remarks>
/// SPEC §6's element example <c>[1170, 372, 80, 30]</c> is an 80×30 control.
/// As left/top/right/bottom those numbers would be inverted, so every bounds
/// array in the session (monitor, window, element, capture) uses the same
/// origin-plus-size reading. The right and bottom edges are exclusive.
/// </remarks>
[JsonConverter(typeof(BoundsJsonConverter))]
public readonly record struct Bounds(int X, int Y, int Width, int Height)
{
    public bool Contains(PixelPoint point)
    {
        long right = (long)X + Width;
        long bottom = (long)Y + Height;
        return point.X >= X && point.X < right && point.Y >= Y && point.Y < bottom;
    }
}
