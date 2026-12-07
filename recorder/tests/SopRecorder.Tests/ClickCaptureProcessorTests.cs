using SopRecorder.Core.Capture;
using SopRecorder.Core.Coordinates;
using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class ClickCaptureProcessorTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 16, 52, 4, TimeSpan.Zero);

    [Fact(DisplayName = "No events while paused")]
    public async Task Paused_records_nothing()
    {
        var harness = new Harness(SessionPhase.Paused);
        await harness.Processor.HandleAsync(Click(300, 250));

        Assert.Empty(harness.Store.Events);
        Assert.Equal(0, harness.Probe.Calls);
        Assert.Equal(0, harness.Capturer.Calls);
        Assert.Equal(0, harness.Lookup.Calls);
    }

    [Fact(DisplayName = "Idle records nothing")]
    public async Task Idle_records_nothing()
    {
        var harness = new Harness(SessionPhase.Idle);
        await harness.Processor.HandleAsync(Click(300, 250));
        Assert.Empty(harness.Store.Events);
        Assert.Equal(0, harness.Capturer.Calls);
    }

    [Fact(DisplayName = "Ignored own-window clicks")]
    public async Task Own_window_is_ignored()
    {
        var harness = new Harness(SessionPhase.Recording);
        harness.Probe.Context = Context(own: true);
        await harness.Processor.HandleAsync(Click(10, 10));

        Assert.Empty(harness.Store.Events);
        Assert.Equal(1, harness.Probe.Calls);
        Assert.Equal(0, harness.Capturer.Calls);
        Assert.Equal(0, harness.Lookup.Calls);
    }

    [Fact(DisplayName = "Middle button is not stored")]
    public async Task Middle_button_is_not_stored()
    {
        var harness = new Harness(SessionPhase.Recording);
        await harness.Processor.HandleAsync(Click(300, 250, MouseMessageMap.MiddleDown));
        Assert.Empty(harness.Store.Events);
        Assert.Equal(0, harness.Probe.Calls);
    }

    [Fact(DisplayName = "Screenshot is taken before the UIA lookup")]
    public async Task Screenshot_precedes_lookup()
    {
        var harness = new Harness(SessionPhase.Recording);
        harness.Lookup.Handler = (_, _) => new ElementLookupResult(Named("Save", "Button"), false);
        await harness.Processor.HandleAsync(Click(300, 250));

        Assert.Equal(new[] { "shot", "uia" }, harness.Order);
        var stored = Assert.Single(harness.Store.Events);
        Assert.Equal(EventType.Click, stored.Type);
        Assert.Equal("left", stored.Button);
        Assert.Equal(LabelSource.Uia, stored.LabelSource);
        Assert.Equal("Save", stored.Element?.Name);
        Assert.Equal("notepad.exe", stored.Window?.Process);
        Assert.Null(stored.Text);
        Assert.NotNull(stored.Shot);
        Assert.Equal("shots/0001.png", stored.Shot.File);
        Assert.Equal(new Bounds(100, 50, 800, 600), stored.Shot.CaptureBounds);
        var expected = ScreenshotCoordinates.ToScreenshotPixel(
            new PixelPoint(300, 250),
            new Bounds(0, 0, 1920, 1080),
            1.5,
            new Bounds(100, 50, 800, 600));
        Assert.Equal(expected, stored.Shot.Click);
        Assert.Equal(new PixelPoint(200, 200), stored.Shot.Click);
        Assert.Equal(300, harness.Lookup.LastX);
        Assert.Equal(250, harness.Lookup.LastY);
    }

    [Fact(DisplayName = "labelSource none on timeout")]
    public async Task Timeout_keeps_the_event_with_label_source_none()
    {
        var harness = new Harness(SessionPhase.Recording);
        harness.Lookup.Handler = (_, _) => ElementLookupResult.Timeout;
        await harness.Processor.HandleAsync(Click(300, 250));

        var stored = Assert.Single(harness.Store.Events);
        Assert.Equal(LabelSource.None, stored.LabelSource);
        Assert.Null(stored.Element);
        Assert.NotNull(stored.Shot);
        Assert.Equal(1, harness.Capturer.Calls);
    }

    [Fact(DisplayName = "labelSource none when lookup finds nothing")]
    public async Task Missing_element_keeps_the_event()
    {
        var harness = new Harness(SessionPhase.Recording);
        harness.Lookup.Handler = (_, _) => ElementLookupResult.Missing;
        await harness.Processor.HandleAsync(Click(300, 250, MouseMessageMap.RightDown));

        var stored = Assert.Single(harness.Store.Events);
        Assert.Equal(EventType.RightClick, stored.Type);
        Assert.Equal("right", stored.Button);
        Assert.Equal(LabelSource.None, stored.LabelSource);
        Assert.Null(stored.Element);
    }

    [Fact(DisplayName = "Rapid-click reuse skips the second capture")]
    public async Task Rapid_clicks_in_the_same_window_reuse_the_screenshot()
    {
        var harness = new Harness(SessionPhase.Recording);
        await harness.Processor.HandleAsync(Click(300, 250, time: T0));
        await harness.Processor.HandleAsync(Click(310, 260, time: T0.AddMilliseconds(100)));
        await harness.Processor.HandleAsync(Click(320, 270, time: T0.AddMilliseconds(100 + 150)));

        Assert.Equal(2, harness.Capturer.Calls);
        Assert.Equal(3, harness.Lookup.Calls);
        Assert.Equal(3, harness.Store.Events.Count);
        Assert.Equal("shots/0001.png", harness.Store.Events[0].Shot?.File);
        Assert.Equal("shots/0001.png", harness.Store.Events[1].Shot?.File);
        Assert.Equal(harness.Store.Events[0].Shot?.CaptureBounds, harness.Store.Events[1].Shot?.CaptureBounds);
        Assert.Equal("shots/0002.png", harness.Store.Events[2].Shot?.File);
    }

    [Fact]
    public async Task A_different_window_captures_again_inside_the_rapid_gap()
    {
        var harness = new Harness(SessionPhase.Recording);
        await harness.Processor.HandleAsync(Click(300, 250, time: T0));
        harness.Probe.Context = Context(hwnd: 99);
        await harness.Processor.HandleAsync(Click(20, 20, time: T0.AddMilliseconds(40)));
        Assert.Equal(2, harness.Capturer.Calls);
    }

    [Fact(DisplayName = "Edge click is clamped and still recorded")]
    public async Task Edge_click_is_clamped_and_recorded()
    {
        var monitor = new Bounds(0, 0, 100, 80);
        var harness = new Harness(SessionPhase.Recording);
        harness.Probe.Context = Context(monitor: monitor, window: monitor, preferMonitor: true);
        await harness.Processor.HandleAsync(Click(100, 10));

        var stored = Assert.Single(harness.Store.Events);
        Assert.Equal(99, stored.Screen?.X);
        Assert.Equal(10, stored.Screen?.Y);
        Assert.NotNull(stored.Shot);
        Assert.Equal(new PixelPoint(99, 10), stored.Shot.Click);
        Assert.Equal(monitor, stored.Shot.CaptureBounds);
    }

    [Fact]
    public async Task Far_outside_click_uses_the_virtual_screen_and_is_not_dropped()
    {
        var monitor = new Bounds(0, 0, 100, 80);
        var virtualScreen = new Bounds(0, 0, 200, 100);
        var harness = new Harness(SessionPhase.Recording);
        harness.Probe.Context = Context(monitor: monitor, window: monitor, virtualScreen: virtualScreen, preferMonitor: true);
        await harness.Processor.HandleAsync(Click(500, 500));

        var stored = Assert.Single(harness.Store.Events);
        Assert.Equal(199, stored.Screen?.X);
        Assert.Equal(99, stored.Screen?.Y);
        Assert.Equal(virtualScreen, stored.Shot?.CaptureBounds);
        Assert.Equal(new PixelPoint(199, 99), stored.Shot?.Click);
    }

    [Fact]
    public async Task Explorer_clicks_are_tagged_explorer_exe()
    {
        var harness = new Harness(SessionPhase.Recording);
        harness.Probe.Context = Context(process: "Explorer", title: "Program Manager");
        await harness.Processor.HandleAsync(Click(4, 4));
        var stored = Assert.Single(harness.Store.Events);
        Assert.Equal("explorer.exe", stored.Window?.Process);
    }

    [Fact]
    public async Task Second_left_click_within_the_double_click_time_is_doubleClick()
    {
        var harness = new Harness(SessionPhase.Recording);
        await harness.Processor.HandleAsync(Click(300, 250, time: T0));
        await harness.Processor.HandleAsync(Click(302, 251, time: T0.AddMilliseconds(200)));
        Assert.Equal(EventType.Click, harness.Store.Events[0].Type);
        Assert.Equal(EventType.DoubleClick, harness.Store.Events[1].Type);
        Assert.Equal("left", harness.Store.Events[1].Button);
    }

    [Fact]
    public async Task Elevated_process_notifies_once()
    {
        var harness = new Harness(SessionPhase.Recording);
        harness.Probe.Context = Context(elevated: 77);
        await harness.Processor.HandleAsync(Click(300, 250, time: T0));
        await harness.Processor.HandleAsync(Click(300, 250, time: T0.AddSeconds(1)));
        Assert.Equal(new[] { ElevationNotices.Message }, harness.Notices);
    }

    private static RawMouseInput Click(int x, int y, int message = MouseMessageMap.LeftDown, DateTimeOffset? time = null) =>
        new(x, y, message, time ?? T0, 10);

    private static ElementSnapshot Named(string name, string controlType) => new(
        new NameCandidates(name, null, null, null, null),
        controlType,
        "id",
        "Class",
        new Bounds(40, 40, 80, 24),
        false,
        new string?[] { "Toolbar" },
        null);

    private static ClickCaptureContext Context(
        long hwnd = 10,
        bool own = false,
        string process = "notepad",
        string title = "Untitled - Notepad",
        Bounds? window = null,
        Bounds? monitor = null,
        Bounds? virtualScreen = null,
        bool preferMonitor = false,
        int elevated = 0)
    {
        var mon = monitor ?? new Bounds(0, 0, 1920, 1080);
        return new ClickCaptureContext(
            hwnd,
            42,
            process,
            title,
            window ?? new Bounds(100, 50, 800, 600),
            own,
            preferMonitor,
            mon,
            0,
            1.5,
            virtualScreen ?? mon,
            elevated);
    }

    private sealed class Harness
    {
        public Harness(SessionPhase phase)
        {
            Probe = new FakeProbe(Context());
            Capturer = new FakeCapturer(Order);
            Lookup = new FakeLookup(Order);
            Store = new FakeStore();
            Processor = new ClickCaptureProcessor(
                () => phase,
                Probe,
                Capturer,
                Lookup,
                Store,
                notice => Notices.Add(notice),
                DoubleClickPolicy.Default);
        }

        public FakeProbe Probe { get; }

        public FakeCapturer Capturer { get; }

        public FakeLookup Lookup { get; }

        public FakeStore Store { get; }

        public ClickCaptureProcessor Processor { get; }

        public List<string> Order { get; } = new();

        public List<string> Notices { get; } = new();
    }

    private sealed class FakeProbe : IClickContextProbe
    {
        public FakeProbe(ClickCaptureContext context) => Context = context;

        public ClickCaptureContext Context { get; set; }

        public int Calls { get; private set; }

        public ClickCaptureContext Probe(int x, int y, long foregroundHwnd)
        {
            Calls++;
            return Context;
        }
    }

    private sealed class FakeCapturer : IWindowCapturer
    {
        private readonly List<string> _order;

        public FakeCapturer(List<string> order) => _order = order;

        public int Calls { get; private set; }

        public byte[]? CapturePng(Bounds bounds)
        {
            Calls++;
            _order.Add("shot");
            return new byte[] { 0x89, 0x50, 0x4E, 0x47 };
        }
    }

    private sealed class FakeLookup : IElementLookup
    {
        private readonly List<string> _order;

        public FakeLookup(List<string> order) => _order = order;

        public int Calls { get; private set; }

        public int LastX { get; private set; }

        public int LastY { get; private set; }

        public Func<int, int, ElementLookupResult>? Handler { get; set; }

        public ElementLookupResult Lookup(int x, int y, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Calls++;
            LastX = x;
            LastY = y;
            _order.Add("uia");
            return Handler?.Invoke(x, y) ?? ElementLookupResult.Missing;
        }
    }

    private sealed class FakeStore : IClickEventStore
    {
        public List<SessionEvent> Events { get; } = new();

        public int Screenshots { get; private set; }

        public Task<SessionEvent?> CommitClickAsync(
            SessionEvent sessionEvent,
            ReadOnlyMemory<byte>? newScreenshotPng,
            CancellationToken cancellationToken = default)
        {
            var stored = sessionEvent;
            if (newScreenshotPng is { Length: > 0 } && stored.Shot is not null)
            {
                Screenshots++;
                stored = stored with { Shot = stored.Shot with { File = SessionWriter.ShotRelativePath(Screenshots) } };
            }

            stored = stored with { Index = Events.Count + 1 };
            Events.Add(stored);
            return Task.FromResult<SessionEvent?>(stored);
        }
    }
}
