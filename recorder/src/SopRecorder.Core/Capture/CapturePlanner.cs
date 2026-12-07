using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// Where to BitBlt, and the click point that is safe to pass to screenshot coordinate conversion.
/// </summary>
public static class CapturePlanner
{
    public readonly record struct CapturePlan(
        Bounds CaptureBounds,
        Bounds CoordinateBounds,
        int MonitorId,
        double Scale,
        PixelPoint Click,
        bool VirtualScreenFallback);

    public static bool TryPlan(ClickCaptureContext context, PixelPoint raw, out CapturePlan plan)
    {
        ArgumentNullException.ThrowIfNull(context);

        var monitor = context.MonitorBounds;
        var virtualBounds = context.VirtualScreenBounds;
        var distance = ClickPointClamp.OutsideDistance(raw, monitor);

        Bounds coordinate;
        PixelPoint click;
        var virtualFallback = false;

        if (distance == 0)
        {
            coordinate = monitor;
            click = raw;
        }
        else if (distance <= ClickPointClamp.EdgeSlackPixels
            && ClickPointClamp.TryClampInside(raw, monitor, out var edge))
        {
            coordinate = monitor;
            click = edge;
        }
        else if (ClickPointClamp.TryClampInside(raw, virtualBounds, out var virtualClick))
        {
            coordinate = virtualBounds;
            click = virtualClick;
            virtualFallback = true;
        }
        else
        {
            plan = default;
            return false;
        }

        if (!coordinate.Contains(click)
            && !ClickPointClamp.TryClampInside(click, coordinate, out click))
        {
            plan = default;
            return false;
        }

        Bounds capture;
        if (virtualFallback)
            capture = virtualBounds;
        else if (context.PreferMonitorCapture || context.WindowBounds.Width <= 0 || context.WindowBounds.Height <= 0)
            capture = monitor.Width > 0 && monitor.Height > 0 ? monitor : virtualBounds;
        else
            capture = context.WindowBounds;

        if (capture.Width <= 0 || capture.Height <= 0)
        {
            plan = default;
            return false;
        }

        var scale = context.MonitorScale;
        if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0)
            scale = 1;

        plan = new CapturePlan(capture, coordinate, context.MonitorId, scale, click, virtualFallback);
        return coordinate.Contains(click);
    }
}
