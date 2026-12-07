namespace SopRecorder.Core.Session;

/// <summary>
/// <c>events[].shot</c>. <see cref="Click"/> is relative to the screenshot, in physical pixels.
/// </summary>
public sealed record ShotInfo(string File, PixelPoint Click, Bounds CaptureBounds);
