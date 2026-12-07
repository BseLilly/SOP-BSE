using SopRecorder.Core.Capture;
using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class MouseMessageMapTests
{
    [Fact]
    public void Left_down_is_click_and_right_down_is_right_click()
    {
        Assert.True(MouseMessageMap.TryMap(MouseMessageMap.LeftDown, out var left, out var leftButton));
        Assert.Equal(EventType.Click, left);
        Assert.Equal("left", leftButton);

        Assert.True(MouseMessageMap.TryMap(MouseMessageMap.RightDown, out var right, out var rightButton));
        Assert.Equal(EventType.RightClick, right);
        Assert.Equal("right", rightButton);

        Assert.True(MouseMessageMap.TryMap(MouseMessageMap.LeftDouble, out var dbl, out var dblButton));
        Assert.Equal(EventType.DoubleClick, dbl);
        Assert.Equal("left", dblButton);
    }

    [Fact]
    public void Middle_and_move_are_not_events()
    {
        Assert.False(MouseMessageMap.TryMap(MouseMessageMap.MiddleDown, out _, out _));
        Assert.False(MouseMessageMap.TryMap(MouseMessageMap.MiddleDouble, out _, out _));
        Assert.False(MouseMessageMap.TryMap(MouseMessageMap.XButtonDown, out _, out _));
        Assert.False(MouseMessageMap.TryMap(0x0200, out _, out _));
        Assert.True(MouseMessageMap.IsButtonDown(MouseMessageMap.MiddleDown));
        Assert.False(MouseMessageMap.IsButtonDown(0x0200));
    }

    [Fact]
    public void Second_left_click_inside_the_system_double_click_time_is_a_double_click()
    {
        var classifier = new DoubleClickClassifier(new DoubleClickPolicy(TimeSpan.FromMilliseconds(500), 4));
        var t0 = new DateTimeOffset(2026, 12, 7, 16, 0, 0, TimeSpan.Zero);
        var first = classifier.Apply(EventType.Click, "left", new PixelPoint(10, 10), t0);
        var second = classifier.Apply(EventType.Click, "left", new PixelPoint(12, 11), t0.AddMilliseconds(500));
        var later = classifier.Apply(EventType.Click, "left", new PixelPoint(12, 11), t0.AddMilliseconds(500).AddMilliseconds(501));
        var right = classifier.Apply(EventType.RightClick, "right", new PixelPoint(12, 11), t0.AddMilliseconds(10));

        Assert.Equal(EventType.Click, first);
        Assert.Equal(EventType.DoubleClick, second);
        Assert.Equal(EventType.Click, later);
        Assert.Equal(EventType.RightClick, right);
    }
}
