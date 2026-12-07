using SopRecorder.Core.Coordinates;
using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class ScreenshotCoordinateTests
{
    [Fact(DisplayName = "Scale factor 100%")]
    public void Scale_factor_100()
    {
        var monitor = new Bounds(0, 0, 1920, 1080);
        var capture = new Bounds(100, 50, 800, 600);
        var actual = ScreenshotCoordinates.ToScreenshotPixel(new PixelPoint(300, 250), monitor, 1.0, capture);
        Assert.Equal(new PixelPoint(200, 200), actual);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ScreenshotCoordinates.ToScreenshotPixel(new PixelPoint(300, 250), monitor, 0, capture));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ScreenshotCoordinates.ToScreenshotPixel(new PixelPoint(300, 250), monitor, double.NaN, capture));
    }

    [Fact(DisplayName = "Scale factor 125%")]
    public void Scale_factor_125()
    {
        AssertUnscaled(
            scale: 1.25,
            monitor: new Bounds(0, 0, 1920, 1080),
            capture: new Bounds(0, 0, 1920, 1080),
            point: new PixelPoint(500, 250),
            expected: new PixelPoint(500, 250));
    }

    [Fact(DisplayName = "Scale factor 150%")]
    public void Scale_factor_150()
    {
        // SPEC §6 example: physical click on a 150% monitor, capture origin at (0, 0).
        AssertUnscaled(
            scale: 1.5,
            monitor: new Bounds(0, 0, 2560, 1440),
            capture: new Bounds(0, 0, 1920, 1080),
            point: new PixelPoint(1204, 388),
            expected: new PixelPoint(1204, 388));
    }

    [Fact(DisplayName = "Scale factor 200%")]
    public void Scale_factor_200()
    {
        AssertUnscaled(
            scale: 2.0,
            monitor: new Bounds(0, 0, 3840, 2160),
            capture: new Bounds(10, 20, 1000, 800),
            point: new PixelPoint(410, 220),
            expected: new PixelPoint(400, 200));
    }

    [Fact(DisplayName = "Negative-origin monitor")]
    public void Negative_origin_monitor()
    {
        var leftOfPrimary = new Bounds(-1920, 0, 1920, 1080);
        var onLeftMonitor = ScreenshotCoordinates.ToScreenshotPixel(
            new PixelPoint(-100, 240),
            leftOfPrimary,
            monitorScale: 1.0);
        Assert.Equal(new PixelPoint(1820, 240), onLeftMonitor);

        var windowOnLeft = ScreenshotCoordinates.ToScreenshotPixel(
            new PixelPoint(-700, 180),
            leftOfPrimary,
            monitorScale: 1.25,
            captureBounds: new Bounds(-800, 100, 400, 300));
        Assert.Equal(new PixelPoint(100, 80), windowOnLeft);
        Assert.NotEqual(
            new PixelPoint((int)Math.Round(100 / 1.25), (int)Math.Round(80 / 1.25)),
            windowOnLeft);

        var abovePrimary = new Bounds(0, -1080, 1920, 1080);
        var onAboveMonitor = ScreenshotCoordinates.ToScreenshotPixel(
            new PixelPoint(15, -30),
            abovePrimary,
            monitorScale: 2.0);
        Assert.Equal(new PixelPoint(15, 1050), onAboveMonitor);
        Assert.NotEqual(new PixelPoint(8, 525), onAboveMonitor);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ScreenshotCoordinates.ToScreenshotPixel(new PixelPoint(0, 0), leftOfPrimary, 1.0));
    }

    private static void AssertUnscaled(double scale, Bounds monitor, Bounds capture, PixelPoint point, PixelPoint expected)
    {
        var actual = ScreenshotCoordinates.ToScreenshotPixel(point, monitor, scale, capture);
        Assert.Equal(expected, actual);

        var divided = new PixelPoint(
            (int)Math.Round((point.X - capture.X) / scale),
            (int)Math.Round((point.Y - capture.Y) / scale));
        Assert.NotEqual(divided, actual);
    }
}
