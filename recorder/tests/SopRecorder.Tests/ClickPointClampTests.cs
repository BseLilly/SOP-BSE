using SopRecorder.Core.Capture;
using SopRecorder.Core.Coordinates;
using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class ClickPointClampTests
{
    [Fact(DisplayName = "Edge click is clamped into the monitor")]
    public void Exclusive_edge_is_clamped_and_converts()
    {
        var monitor = new Bounds(0, 0, 1920, 1080);
        var onExclusiveEdge = new PixelPoint(1920, 10);
        Assert.Equal(1, ClickPointClamp.OutsideDistance(onExclusiveEdge, monitor));
        Assert.False(monitor.Contains(onExclusiveEdge));

        Assert.True(ClickPointClamp.TryClampInside(onExclusiveEdge, monitor, out var clamped));
        Assert.Equal(new PixelPoint(1919, 10), clamped);
        Assert.True(monitor.Contains(clamped));

        var shot = ScreenshotCoordinates.ToScreenshotPixel(clamped, monitor, 1.5, monitor);
        Assert.Equal(new PixelPoint(1919, 10), shot);

        var aboveLeft = new PixelPoint(-1, -1);
        Assert.True(ClickPointClamp.TryClampInside(aboveLeft, monitor, out var origin));
        Assert.Equal(new PixelPoint(0, 0), origin);

        var negativeMonitor = new Bounds(-1920, 0, 1920, 1080);
        var justOutside = new PixelPoint(-1921, 40);
        Assert.Equal(1, ClickPointClamp.OutsideDistance(justOutside, negativeMonitor));
        Assert.True(ClickPointClamp.TryClampInside(justOutside, negativeMonitor, out var pulled));
        Assert.Equal(new PixelPoint(-1920, 40), pulled);
        var relative = ScreenshotCoordinates.ToScreenshotPixel(pulled, negativeMonitor, 1);
        Assert.Equal(new PixelPoint(0, 40), relative);
    }

    [Fact(DisplayName = "Edge click plans a capture instead of failing")]
    public void Planner_clamps_the_edge_and_falls_back_when_the_point_is_far_outside()
    {
        var monitor = new Bounds(0, 0, 100, 80);
        var virtualScreen = new Bounds(0, 0, 200, 100);
        var edge = CapturePlanner.TryPlan(Context(monitor, virtualScreen), new PixelPoint(100, 10), out var edgePlan);
        Assert.True(edge);
        Assert.False(edgePlan.VirtualScreenFallback);
        Assert.Equal(new PixelPoint(99, 10), edgePlan.Click);
        Assert.Equal(monitor, edgePlan.CoordinateBounds);
        var edgeShot = ScreenshotCoordinates.ToScreenshotPixel(
            edgePlan.Click,
            edgePlan.CoordinateBounds,
            edgePlan.Scale,
            edgePlan.CaptureBounds);
        Assert.Equal(new PixelPoint(99, 10), edgeShot);

        var far = CapturePlanner.TryPlan(Context(monitor, virtualScreen), new PixelPoint(500, 500), out var farPlan);
        Assert.True(far);
        Assert.True(farPlan.VirtualScreenFallback);
        Assert.Equal(virtualScreen, farPlan.CaptureBounds);
        Assert.True(virtualScreen.Contains(farPlan.Click));
        Assert.Equal(new PixelPoint(199, 99), farPlan.Click);
        var farShot = ScreenshotCoordinates.ToScreenshotPixel(
            farPlan.Click,
            farPlan.CoordinateBounds,
            farPlan.Scale,
            farPlan.CaptureBounds);
        Assert.Equal(new PixelPoint(199, 99), farShot);
    }

    private static ClickCaptureContext Context(Bounds monitor, Bounds virtualScreen) => new(
        RootHwnd: 7,
        ProcessId: 1,
        ProcessName: "notepad",
        WindowTitle: "Untitled",
        WindowBounds: monitor,
        IsRecorderWindow: false,
        PreferMonitorCapture: true,
        monitor,
        MonitorId: 0,
        MonitorScale: 1,
        virtualScreen,
        ElevatedProcessId: 0);
}
