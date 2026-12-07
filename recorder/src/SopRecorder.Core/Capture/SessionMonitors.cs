using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// Picks the session-header monitor for a click so <c>screen.monitor</c> matches <c>machine.monitors</c>.
/// </summary>
public static class SessionMonitors
{
    public static MonitorInfo Select(
        PixelPoint point,
        Bounds nativeBounds,
        double nativeScale,
        IReadOnlyList<MonitorInfo> sessionMonitors)
    {
        if (sessionMonitors.Count == 0)
        {
            var scale = nativeScale > 0 && !double.IsNaN(nativeScale) && !double.IsInfinity(nativeScale)
                ? nativeScale
                : 1;
            return new MonitorInfo(0, nativeBounds, scale);
        }

        foreach (var monitor in sessionMonitors)
        {
            if (monitor.Bounds.Equals(nativeBounds))
                return monitor;
        }

        foreach (var monitor in sessionMonitors)
        {
            if (monitor.Bounds.Contains(point))
                return monitor;
        }

        var best = sessionMonitors[0];
        var bestDistance = int.MaxValue;
        foreach (var monitor in sessionMonitors)
        {
            var distance = ClickPointClamp.OutsideDistance(point, monitor.Bounds);
            if (distance < bestDistance)
            {
                best = monitor;
                bestDistance = distance;
            }
        }

        return best;
    }
}
