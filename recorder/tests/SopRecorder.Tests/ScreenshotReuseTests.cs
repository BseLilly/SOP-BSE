using SopRecorder.Core.Capture;

namespace SopRecorder.Tests;

public class ScreenshotReuseTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 16, 52, 0, TimeSpan.Zero);

    [Theory(DisplayName = "Rapid-click reuse")]
    [InlineData(0, true)]
    [InlineData(149, true)]
    [InlineData(150, false)]
    [InlineData(151, false)]
    public void Same_window_under_150ms_reuses(int gapMs, bool reuse)
    {
        var actual = ScreenshotReuseState.ShouldReuse(
            hasPrevious: true,
            previous: T0,
            current: T0.AddMilliseconds(gapMs),
            previousWindow: 5,
            currentWindow: 5);
        Assert.Equal(reuse, actual);
    }

    [Fact]
    public void A_different_window_does_not_reuse()
    {
        Assert.False(ScreenshotReuseState.ShouldReuse(true, T0, T0.AddMilliseconds(10), 5, 6));
        Assert.False(ScreenshotReuseState.ShouldReuse(false, T0, T0.AddMilliseconds(10), 5, 5));
        Assert.False(ScreenshotReuseState.ShouldReuse(true, T0, T0.AddMilliseconds(10), 0, 0));
        Assert.False(ScreenshotReuseState.ShouldReuse(true, T0.AddMilliseconds(10), T0, 5, 5));
    }
}
