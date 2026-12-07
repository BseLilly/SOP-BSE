namespace SopRecorder.Core.Session;

/// <summary>
/// A point in physical pixels. JSON <c>{"x":…,"y":…}</c>.
/// </summary>
public readonly record struct PixelPoint(int X, int Y);
