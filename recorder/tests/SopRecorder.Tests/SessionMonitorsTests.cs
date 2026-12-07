using SopRecorder.Core.Capture;
using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class SessionMonitorsTests
{
    [Fact]
    public void Match_uses_the_session_header_id()
    {
        var monitors = new[]
        {
            new MonitorInfo(0, new Bounds(0, 0, 1920, 1080), 1),
            new MonitorInfo(1, new Bounds(-1920, 0, 1920, 1080), 1.25),
        };

        var left = SessionMonitors.Select(new PixelPoint(-100, 20), monitors[1].Bounds, 1.25, monitors);
        Assert.Equal(1, left.Id);
        Assert.Equal(1.25, left.Scale);

        var edge = SessionMonitors.Select(new PixelPoint(-1921, 20), monitors[1].Bounds, 9, monitors);
        Assert.Equal(1, edge.Id);
    }
}
