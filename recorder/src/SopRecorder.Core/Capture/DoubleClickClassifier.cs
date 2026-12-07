using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// When Windows does not deliver <c>WM_LBUTTONDBLCLK</c> to the low-level hook,
/// the second left click inside the system double-click time and distance is a double-click.
/// The first click stays a click. Right-clicks are unchanged.
/// </summary>
public sealed class DoubleClickClassifier
{
    private readonly TimeSpan _interval;
    private readonly int _distance;
    private bool _armed;
    private DateTimeOffset _lastTime;
    private PixelPoint _lastPoint;

    public DoubleClickClassifier(DoubleClickPolicy policy)
    {
        _interval = policy.Interval;
        _distance = policy.DistancePixels;
    }

    public EventType Apply(EventType type, string button, PixelPoint point, DateTimeOffset time)
    {
        if (!string.Equals(button, "left", StringComparison.Ordinal))
            return type;

        if (type == EventType.DoubleClick)
        {
            _armed = false;
            return EventType.DoubleClick;
        }

        if (_armed
            && time >= _lastTime
            && time - _lastTime <= _interval
            && Math.Abs(point.X - _lastPoint.X) <= _distance
            && Math.Abs(point.Y - _lastPoint.Y) <= _distance)
        {
            _armed = false;
            return EventType.DoubleClick;
        }

        _armed = true;
        _lastTime = time;
        _lastPoint = point;
        return EventType.Click;
    }
}
