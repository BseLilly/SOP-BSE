using SopRecorder.Core.Capture;
using SopRecorder.Core.Config;
using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class UiaSurfacePolicyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 13, 46, 13, TimeSpan.Zero);

    [Theory]
    [MemberData(nameof(UnsafeClasses))]
    public void Revit_cef_class_is_unsafe(string windowClass)
    {
        Assert.True(UiaSurfacePolicy.IsUnsafe("Revit", [windowClass]));
        Assert.True(UiaSurfacePolicy.IsUnsafe("Revit.exe", ["HwndWrapper", windowClass, "Afx:006A0000:8"]));
        Assert.True(UiaSurfacePolicy.IsUnsafe("REVIT.EXE", [windowClass.ToLowerInvariant()]));
    }

    [Theory]
    [MemberData(nameof(UnsafeClasses))]
    public void Same_class_outside_revit_is_safe(string windowClass)
    {
        Assert.False(UiaSurfacePolicy.IsUnsafe("chrome", [windowClass]));
        Assert.False(UiaSurfacePolicy.IsUnsafe("msedge.exe", [windowClass]));
        Assert.False(UiaSurfacePolicy.IsUnsafe("notepad.exe", [windowClass]));
    }

    [Fact]
    public void Revit_ribbon_menu_and_dialog_classes_stay_safe()
    {
        Assert.False(UiaSurfacePolicy.IsUnsafe("Revit", ["NetUIHWND"]));
        Assert.False(UiaSurfacePolicy.IsUnsafe("Revit.exe", ["HwndWrapper[Revit.exe;;1a2b]"]));
        Assert.False(UiaSurfacePolicy.IsUnsafe("Revit", ["#32768"]));
        Assert.False(UiaSurfacePolicy.IsUnsafe("Revit", ["#32770"]));
        Assert.False(UiaSurfacePolicy.IsUnsafe("Revit", null));
        Assert.False(UiaSurfacePolicy.IsUnsafe("Revit", []));
        Assert.False(UiaSurfacePolicy.IsUnsafe("Revit", ["  "]));
    }

    [Fact]
    public void Only_revit_is_guarded()
    {
        Assert.True(UiaSurfacePolicy.IsGuarded("Revit"));
        Assert.True(UiaSurfacePolicy.IsGuarded("revit.exe"));
        Assert.False(UiaSurfacePolicy.IsGuarded("chrome.exe"));
        Assert.False(UiaSurfacePolicy.IsGuarded("RevitAPI.exe"));
    }

    [Fact]
    public void One_in_flight_revit_call_blocks_only_revit()
    {
        var flight = new UiaFlightCounter();
        Assert.False(flight.Blocks("Revit"));

        flight.Enter("notepad.exe");
        Assert.False(flight.Blocks("notepad.exe"));
        Assert.False(flight.Blocks("Revit"));

        flight.Enter("Revit.exe");
        Assert.True(flight.Blocks("Revit"));
        Assert.True(flight.Blocks("revit"));
        Assert.False(flight.Blocks("chrome"));

        flight.Leave("Revit");
        Assert.False(flight.Blocks("Revit.exe"));
        flight.Leave("Revit");
        Assert.False(flight.Blocks("Revit"));
    }

    [Fact]
    public void Timeout_cools_down_that_revit_hwnd_only()
    {
        var guard = new UiaCallGuard();
        guard.Note("Revit", 50, ElementLookupResult.Timeout, T0);
        Assert.True(guard.IsCoolingDown("Revit.exe", 50, T0.AddSeconds(4)));
        Assert.False(guard.IsCoolingDown("Revit", 51, T0.AddSeconds(1)));
        Assert.False(guard.IsCoolingDown("notepad", 50, T0.AddSeconds(1)));
        Assert.False(guard.IsCoolingDown("Revit", 50, T0.Add(UiaCallGuard.Cooldown)));

        guard.Note("Revit", 88, new ElementLookupResult(Named(), false), T0);
        Assert.False(guard.IsCoolingDown("Revit", 88, T0));

        guard.Note("chrome.exe", 50, ElementLookupResult.Timeout, T0);
        Assert.False(guard.IsCoolingDown("chrome.exe", 50, T0));
    }

    [Fact]
    public void Null_result_does_not_cool_down_the_revit_hwnd()
    {
        var guard = new UiaCallGuard();
        guard.Note("Revit", 77, ElementLookupResult.Missing, T0);
        Assert.False(guard.IsCoolingDown("Revit", 77, T0));
        Assert.False(guard.IsCoolingDown("Revit.exe", 77, T0.AddSeconds(1)));
    }

    [Fact]
    public void Should_query_skips_revit_cef_and_keeps_other_apps()
    {
        var guard = new UiaCallGuard();
        var blocking = new AlwaysBlocks();

        Assert.False(UiaCallGuard.ShouldQuery(guard, null, "Revit", ["Chrome_RenderWidgetHostHWND"], 9, T0));
        Assert.False(UiaCallGuard.ShouldQuery(null, null, "Revit.exe", ["CefBrowserWindow"], 9, T0));
        Assert.True(UiaCallGuard.ShouldQuery(guard, blocking, "chrome", ["Chrome_RenderWidgetHostHWND"], 9, T0));
        Assert.True(UiaCallGuard.ShouldQuery(guard, blocking, "notepad", ["NetUIHWND"], 9, T0));
        Assert.True(UiaCallGuard.ShouldQuery(null, null, "Revit", ["NetUIHWND"], 9, T0));

        var flight = new UiaFlightCounter();
        flight.Enter("Revit");
        Assert.False(UiaCallGuard.ShouldQuery(guard, flight, "Revit", ["NetUIHWND"], 9, T0));
        Assert.True(UiaCallGuard.ShouldQuery(guard, flight, "notepad", ["NetUIHWND"], 9, T0));
    }

    public static IEnumerable<object[]> UnsafeClasses() =>
        UiaSurfacePolicy.UnsafeWindowClasses.Select(name => new object[] { name });

    private static ElementSnapshot Named() => new(
        new NameCandidates("Modify", null, null, null, null),
        "Button",
        "id",
        "NetUIHWND",
        new Bounds(1, 2, 3, 4),
        false,
        ["Ribbon"],
        null);

    private sealed class AlwaysBlocks : IUiaFlight
    {
        public bool Blocks(string? processName) => true;
    }
}

public class RevitUiaLookupTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 8, 13, 46, 13, TimeSpan.Zero);

    [Fact]
    public async Task Home_cef_click_is_stored_without_a_lookup()
    {
        var harness = Harness.For("Revit", 42, ["Chrome_RenderWidgetHostHWND", "Chrome_WidgetWin_1"]);
        await harness.Clicks.HandleAsync(Click(267, 836, T0));

        Assert.Equal(0, harness.Lookup.Calls);
        Assert.Equal(1, harness.Capturer.Calls);
        var stored = Assert.Single(harness.Store.Events);
        Assert.Equal(EventType.Click, stored.Type);
        Assert.Equal("left", stored.Button);
        Assert.Null(stored.Element);
        Assert.Equal(LabelSource.None, stored.LabelSource);
        Assert.Equal("Revit.exe", stored.Window?.Process);
        Assert.Null(stored.Text);
        Assert.NotNull(stored.Shot);
    }

    [Fact]
    public async Task Revit_ribbon_click_still_gets_a_name()
    {
        var harness = Harness.For("Revit.exe", 70, ["NetUIHWND"]);
        harness.Lookup.Result = new ElementLookupResult(Button("Modify"), false);
        await harness.Clicks.HandleAsync(Click(400, 80, T0));

        Assert.Equal(1, harness.Lookup.Calls);
        Assert.Equal("Revit.exe", harness.Lookup.LastProcess);
        var stored = Assert.Single(harness.Store.Events);
        Assert.Equal(LabelSource.Uia, stored.LabelSource);
        Assert.Equal("Modify", stored.Element?.Name);
    }

    [Fact]
    public async Task Chrome_cef_class_still_queries()
    {
        var harness = Harness.For("chrome", 15, ["Chrome_RenderWidgetHostHWND"]);
        harness.Lookup.Result = new ElementLookupResult(Button("Reload"), false);
        await harness.Clicks.HandleAsync(Click(20, 20, T0));

        Assert.Equal(1, harness.Lookup.Calls);
        Assert.Equal("Reload", Assert.Single(harness.Store.Events).Element?.Name);
    }

    [Fact]
    public async Task Failed_revit_lookup_cools_down_that_hwnd()
    {
        var harness = Harness.For("Revit", 50, ["NetUIHWND"]);
        harness.Lookup.Result = ElementLookupResult.Timeout;
        await harness.Clicks.HandleAsync(Click(10, 10, T0));
        await harness.Clicks.HandleAsync(Click(12, 12, T0.AddSeconds(1)));

        Assert.Equal(1, harness.Lookup.Calls);
        Assert.Equal(2, harness.Store.Events.Count);
        Assert.All(harness.Store.Events, stored => Assert.Equal(LabelSource.None, stored.LabelSource));

        harness.Probe.Context = Context("Revit", 51, ["NetUIHWND"]);
        harness.Lookup.Result = new ElementLookupResult(Button("Wall"), false);
        await harness.Clicks.HandleAsync(Click(30, 30, T0.AddSeconds(1)));
        Assert.Equal(2, harness.Lookup.Calls);
        Assert.Equal("Wall", harness.Store.Events[2].Element?.Name);

        harness.Probe.Context = Context("Revit", 50, ["NetUIHWND"]);
        await harness.Clicks.HandleAsync(Click(10, 10, T0.Add(UiaCallGuard.Cooldown)));
        Assert.Equal(3, harness.Lookup.Calls);
    }

    [Fact]
    public async Task Null_revit_lookup_does_not_cool_down_that_hwnd()
    {
        var harness = Harness.For("Revit", 50, ["NetUIHWND"]);
        harness.Lookup.Result = ElementLookupResult.Missing;
        await harness.Clicks.HandleAsync(Click(10, 10, T0));
        harness.Lookup.Result = new ElementLookupResult(Button("Wall"), false);
        await harness.Clicks.HandleAsync(Click(12, 12, T0.AddSeconds(1)));

        Assert.Equal(2, harness.Lookup.Calls);
        Assert.Equal("Wall", harness.Store.Events[1].Element?.Name);
    }

    [Fact]
    public async Task In_flight_revit_call_does_not_start_another()
    {
        var harness = Harness.For("Revit", 70, ["NetUIHWND"]);
        harness.Lookup.RevitBusy = true;
        await harness.Clicks.HandleAsync(Click(10, 10, T0));
        Assert.Equal(0, harness.Lookup.Calls);
        Assert.Equal(LabelSource.None, Assert.Single(harness.Store.Events).LabelSource);

        harness.Probe.Context = Context("notepad", 3, ["Edit"]);
        await harness.Clicks.HandleAsync(Click(10, 10, T0.AddSeconds(1)));
        Assert.Equal(1, harness.Lookup.Calls);
    }

    [Fact]
    public async Task Revit_home_typing_does_not_call_focus_uia()
    {
        var harness = Harness.For("Revit", 42, ["Chrome_WidgetWin_1"]);
        await harness.Keys.HandleAsync(RawInput.TypingKey(T0, 1));
        await harness.Keys.HandleAsync(RawInput.TypingKey(T0.AddSeconds(1), 1));
        await harness.Keys.HandleAsync(RawInput.SessionFlush(T0.AddSeconds(2)));

        Assert.Equal(0, harness.Focus.Calls);
        var stored = Assert.Single(harness.Store.Events);
        Assert.Equal(EventType.Type, stored.Type);
        Assert.Null(stored.Element);
        Assert.Equal(LabelSource.None, stored.LabelSource);
        Assert.Null(stored.Text);
        Assert.Null(stored.Shot);
    }

    [Fact]
    public async Task Revit_ribbon_typing_still_looks_up_focus()
    {
        var harness = Harness.For("Revit.exe", 80, ["NetUIHWND"]);
        harness.Focus.Result = new ElementLookupResult(Button("Type"), false);
        await harness.Keys.HandleAsync(RawInput.TypingKey(T0, 1));

        Assert.Equal(1, harness.Focus.Calls);
        Assert.Equal("Revit.exe", harness.Focus.LastProcess);
    }

    private static RawMouseInput Click(int x, int y, DateTimeOffset time) =>
        new(x, y, MouseMessageMap.LeftDown, time, 10);

    private static ElementSnapshot Button(string name) => new(
        new NameCandidates(name, null, null, null, null),
        "Button",
        "id",
        "Button",
        new Bounds(4, 4, 40, 20),
        false,
        ["Ribbon"],
        null);

    private static ClickCaptureContext Context(string process, long hit, string[] classes) => new(
        10,
        42,
        process,
        "Autodesk Revit 2024.3 - [Home]",
        new Bounds(-11, -11, 3862, 2110),
        false,
        true,
        new Bounds(0, 0, 3840, 2160),
        0,
        1.5,
        new Bounds(0, 0, 3840, 2160),
        0,
        process,
        hit,
        classes);

    private sealed class Harness
    {
        private Harness(string process, long hwnd, string[] classes)
        {
            var guard = new UiaCallGuard();
            Probe = new FakeProbe(Context(process, hwnd, classes));
            Capturer = new FakeCapturer();
            Lookup = new FakeLookup();
            Focus = new FakeFocus();
            Store = new FakeStore();
            var typing = new TypingAggregator();
            Clicks = new ClickCaptureProcessor(
                () => SessionPhase.Recording,
                Probe,
                Capturer,
                Lookup,
                Store,
                _ => { },
                typing: typing,
                blocklist: ProcessBlocklist.Empty,
                uiaGuard: guard);
            Keys = new KeyboardCaptureProcessor(
                () => SessionPhase.Recording,
                new FakeForeground(process, hwnd, classes),
                Focus,
                Store,
                typing,
                ProcessBlocklist.Empty,
                new BlockedAppSignal(_ => { }),
                guard);
        }

        public static Harness For(string process, long hwnd, string[] classes) => new(process, hwnd, classes);

        public FakeProbe Probe { get; }

        public FakeCapturer Capturer { get; }

        public FakeLookup Lookup { get; }

        public FakeFocus Focus { get; }

        public FakeStore Store { get; }

        public ClickCaptureProcessor Clicks { get; }

        public KeyboardCaptureProcessor Keys { get; }
    }

    private sealed class FakeProbe(ClickCaptureContext context) : IClickContextProbe
    {
        public ClickCaptureContext Context { get; set; } = context;

        public ClickCaptureContext Probe(int x, int y, long foregroundHwnd) => Context;
    }

    private sealed class FakeCapturer : IWindowCapturer
    {
        public int Calls { get; private set; }

        public byte[] CapturePng(Bounds bounds)
        {
            Calls++;
            return [0x89, 0x50, 0x4E, 0x47];
        }
    }

    private sealed class FakeLookup : IElementLookup, IUiaFlight
    {
        public int Calls { get; private set; }

        public string? LastProcess { get; private set; }

        public bool RevitBusy { get; set; }

        public ElementLookupResult Result { get; set; } = ElementLookupResult.Missing;

        public bool Blocks(string? processName) => RevitBusy && UiaSurfacePolicy.IsGuarded(processName);

        public ElementLookupResult Lookup(int x, int y, TimeSpan timeout, CancellationToken cancellationToken) =>
            Lookup(x, y, timeout, cancellationToken, null);

        public ElementLookupResult Lookup(
            int x,
            int y,
            TimeSpan timeout,
            CancellationToken cancellationToken,
            string? processName)
        {
            Calls++;
            LastProcess = processName;
            return Result;
        }
    }

    private sealed class FakeFocus : IFocusLookup, IUiaFlight
    {
        public int Calls { get; private set; }

        public string? LastProcess { get; private set; }

        public ElementLookupResult Result { get; set; } = ElementLookupResult.Missing;

        public bool Blocks(string? processName) => false;

        public ElementLookupResult LookupFocused(TimeSpan timeout, CancellationToken cancellationToken) =>
            LookupFocused(timeout, cancellationToken, null);

        public ElementLookupResult LookupFocused(TimeSpan timeout, CancellationToken cancellationToken, string? processName)
        {
            Calls++;
            LastProcess = processName;
            return Result;
        }
    }

    private sealed class FakeForeground(string process, long hwnd, string[] classes) : IForegroundProbe
    {
        public ForegroundTarget Probe(long foregroundHwnd) =>
            new(false, process, "Autodesk Revit 2024.3 - [Home]", new Bounds(0, 0, 800, 600), hwnd, classes);
    }

    private sealed class FakeStore : IClickEventStore
    {
        public List<SessionEvent> Events { get; } = new();

        public Task<SessionEvent?> CommitClickAsync(
            SessionEvent sessionEvent,
            ReadOnlyMemory<byte>? newScreenshotPng,
            CancellationToken cancellationToken = default)
        {
            var stored = sessionEvent;
            if (newScreenshotPng is { Length: > 0 } && stored.Shot is not null)
                stored = stored with { Shot = stored.Shot with { File = "shots/0001.png" } };
            stored = stored with { Index = Events.Count + 1 };
            Events.Add(stored);
            return Task.FromResult<SessionEvent?>(stored);
        }
    }
}
