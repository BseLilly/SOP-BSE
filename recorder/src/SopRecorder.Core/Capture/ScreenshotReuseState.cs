using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// Clicks under 150 ms apart in the same root window share the previous screenshot.
/// The gap is between consecutive clicks. A different window always captures again.
/// </summary>
public sealed class ScreenshotReuseState
{
    public static readonly TimeSpan RapidGap = TimeSpan.FromMilliseconds(150);

    public bool HasShot { get; private set; }

    public DateTimeOffset LastTime { get; private set; }

    public long RootHwnd { get; private set; }

    public string? RelativePath { get; private set; }

    public Bounds CaptureBounds { get; private set; }

    public static bool ShouldReuse(
        bool hasPrevious,
        DateTimeOffset previous,
        DateTimeOffset current,
        long previousWindow,
        long currentWindow)
    {
        if (!hasPrevious || previousWindow == 0 || previousWindow != currentWindow)
            return false;

        var gap = current - previous;
        return gap >= TimeSpan.Zero && gap < RapidGap;
    }

    public bool CanReuse(DateTimeOffset time, long rootHwnd) =>
        ShouldReuse(HasShot && RelativePath is not null, LastTime, time, RootHwnd, rootHwnd);

    public void Note(DateTimeOffset time, long rootHwnd, string relativePath, Bounds captureBounds)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);
        HasShot = true;
        LastTime = time;
        RootHwnd = rootHwnd;
        RelativePath = relativePath;
        CaptureBounds = captureBounds;
    }
}
