namespace SopRecorder.Core.Capture;

/// <summary>
/// Windows double-click time and distance. The hook does not read these.
/// </summary>
public readonly record struct DoubleClickPolicy(TimeSpan Interval, int DistancePixels)
{
    public static DoubleClickPolicy Default { get; } = new(TimeSpan.FromMilliseconds(500), 4);

    public static DoubleClickPolicy FromSystem(int intervalMilliseconds, int distanceX, int distanceY)
    {
        var interval = intervalMilliseconds <= 0
            ? Default.Interval
            : TimeSpan.FromMilliseconds(intervalMilliseconds);
        var distance = Math.Max(distanceX, distanceY);
        if (distance < 0)
            distance = Default.DistancePixels;
        if (distance == 0)
            distance = Default.DistancePixels;
        return new DoubleClickPolicy(interval, distance);
    }
}
