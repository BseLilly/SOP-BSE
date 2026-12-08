using SopRecorder.Core.Capture;
using SopRecorder.Core.Config;
using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class BlockedCaptureTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 16, 52, 4, TimeSpan.Zero);

    [Fact(DisplayName = "A blocklisted click is dropped with no screenshot")]
    public async Task Blocklisted_click_stores_nothing_and_takes_no_screenshot()
    {
        var harness = new Harness();
        harness.ClickProbe.Context = Click("KeePass", "KeePass");

        await harness.Clicks.HandleAsync(Mouse());

        Assert.Empty(harness.Store.Events);
        Assert.Equal(0, harness.Capturer.Calls);
        Assert.Equal(0, harness.PointLookup.Calls);
        Assert.Equal([true], harness.Blocked);
    }

    [Fact(DisplayName = "A blocklisted foreground drops the click")]
    public async Task Blocklisted_foreground_drops_the_click()
    {
        var harness = new Harness();
        harness.ClickProbe.Context = Click("notepad", "KeePass.exe");

        await harness.Clicks.HandleAsync(Mouse());

        Assert.Empty(harness.Store.Events);
        Assert.Equal(0, harness.Capturer.Calls);
        Assert.Equal([true], harness.Blocked);
    }

    [Fact(DisplayName = "Leaving the blocked app records again")]
    public async Task A_later_click_outside_the_blocklist_is_recorded()
    {
        var harness = new Harness();
        harness.ClickProbe.Context = Click("Bitwarden", "Bitwarden");
        await harness.Clicks.HandleAsync(Mouse());
        harness.ClickProbe.Context = Click("notepad", "notepad");
        await harness.Clicks.HandleAsync(Mouse(x: 20));

        Assert.Equal([true, false], harness.Blocked);
        var stored = Assert.Single(harness.Store.Events);
        Assert.Equal(EventType.Click, stored.Type);
        Assert.Null(stored.Text);
        Assert.Equal(1, harness.Capturer.Calls);
    }

    [Fact(DisplayName = "Keys in a blocked app are dropped and not looked up")]
    public async Task Blocklisted_keys_store_nothing()
    {
        var harness = new Harness();
        harness.Foreground.Current = Window("1Password");

        await harness.Keys.HandleAsync(RawInput.TypingKey(T0, 9));
        await harness.Keys.HandleAsync(RawInput.ComboKey(T0.AddMilliseconds(10), 9, flushesTyping: true, "Enter"));

        Assert.Empty(harness.Store.Events);
        Assert.Equal(0, harness.Focus.Calls);
        Assert.Equal(0, harness.Capturer.Calls);
        Assert.Equal([true], harness.Blocked);
    }

    [Fact(DisplayName = "A click in a blocked app still flushes the previous field")]
    public async Task Blocked_click_flushes_typing_from_the_previous_field()
    {
        var harness = new Harness();
        harness.Foreground.Current = Window("notepad");
        harness.Focus.Next = Edit("title", "Title");
        await harness.Keys.HandleAsync(RawInput.TypingKey(T0, 4));

        harness.ClickProbe.Context = Click("LastPass", "LastPass");
        await harness.Clicks.HandleAsync(Mouse(time: T0.AddSeconds(1)));

        var stored = Assert.Single(harness.Store.Events);
        Assert.Equal(EventType.Type, stored.Type);
        Assert.Null(stored.Text);
        Assert.Equal("Title", stored.Element?.Name);
        Assert.Equal(0, harness.Capturer.Calls);
        Assert.Equal([true], harness.Blocked);
    }

    [Fact(DisplayName = "Ctrl+S and Enter are keyCombo events, and Enter flushes typing")]
    public async Task Combo_keys_are_stored_and_enter_flushes_typing()
    {
        var harness = new Harness();
        harness.Foreground.Current = Window("notepad");
        harness.Focus.Next = Edit("title", "Title");
        await harness.Keys.HandleAsync(RawInput.TypingKey(T0, 4));
        await harness.Keys.HandleAsync(RawInput.ComboKey(T0.AddMilliseconds(30), 4, flushesTyping: false, "Ctrl+S"));
        await harness.Keys.HandleAsync(RawInput.ComboKey(T0.AddMilliseconds(40), 4, flushesTyping: true, "Enter"));

        Assert.Equal(3, harness.Store.Events.Count);
        Assert.Equal(EventType.KeyCombo, harness.Store.Events[0].Type);
        Assert.Equal("Ctrl+S", harness.Store.Events[0].Keys);
        Assert.Null(harness.Store.Events[0].Text);
        Assert.Equal(EventType.Type, harness.Store.Events[1].Type);
        Assert.Null(harness.Store.Events[1].Text);
        Assert.Equal("Title", harness.Store.Events[1].Element?.Name);
        Assert.Equal(EventType.KeyCombo, harness.Store.Events[2].Type);
        Assert.Equal("Enter", harness.Store.Events[2].Keys);
        Assert.Null(harness.Store.Events[2].Text);
    }

    [Fact(DisplayName = "A password field gets no keyCombo, and its name is cleared")]
    public async Task Password_field_stores_no_key_combo()
    {
        var harness = new Harness();
        harness.Foreground.Current = Window("notepad");
        harness.Focus.Next = Password();
        await harness.Keys.HandleAsync(RawInput.TypingKey(T0, 4));
        await harness.Keys.HandleAsync(RawInput.ComboKey(T0.AddMilliseconds(20), 4, flushesTyping: false, "Ctrl+S"));
        await harness.Keys.HandleAsync(RawInput.ComboKey(T0.AddMilliseconds(40), 4, flushesTyping: true, "Enter"));

        var stored = Assert.Single(harness.Store.Events);
        Assert.Equal(EventType.Type, stored.Type);
        Assert.Null(stored.Text);
        Assert.Null(stored.Keys);
        Assert.True(stored.Element?.IsPassword);
        Assert.Null(stored.Element?.Name);
        Assert.DoesNotContain(harness.Store.Events, item => item.Type == EventType.KeyCombo);
    }

    [Fact(DisplayName = "Keys while our own window is focused are ignored")]
    public async Task Own_window_keys_are_ignored()
    {
        var harness = new Harness();
        harness.Foreground.Current = new ForegroundTarget(true, "SopRecorder", "SOP Recorder", default);
        await harness.Keys.HandleAsync(RawInput.TypingKey(T0, 1));
        Assert.Empty(harness.Store.Events);
        Assert.Equal(0, harness.Focus.Calls);
    }

    [Fact(DisplayName = "Pause flushes the open field through the processor")]
    public async Task Pause_flush_writes_the_type_event()
    {
        var harness = new Harness();
        harness.Foreground.Current = Window("notepad");
        harness.Focus.Next = Edit("title", "Title");
        await harness.Keys.HandleAsync(RawInput.TypingKey(T0, 4));
        await harness.Keys.HandleAsync(RawInput.SessionFlush(T0.AddSeconds(1)));

        var stored = Assert.Single(harness.Store.Events);
        Assert.Equal(EventType.Type, stored.Type);
        Assert.Null(stored.Text);
        Assert.Null(stored.Shot);
    }

    private static RawMouseInput Mouse(int x = 10, DateTimeOffset? time = null) =>
        new(x, 12, MouseMessageMap.LeftDown, time ?? T0, 8);

    private static ClickCaptureContext Click(string process, string foreground) => new(
        10,
        42,
        process,
        "Window",
        new Bounds(0, 0, 400, 300),
        false,
        false,
        new Bounds(0, 0, 1920, 1080),
        0,
        1,
        new Bounds(0, 0, 1920, 1080),
        0,
        foreground);

    private static ForegroundTarget Window(string process) =>
        new(false, process, "Untitled - Notepad", new Bounds(0, 0, 800, 600));

    private static ElementLookupResult Edit(string key, string name) =>
        new(new ElementSnapshot(
            new NameCandidates(name, null, null, null, null),
            "Edit",
            key,
            "Edit",
            new Bounds(4, 8, 40, 16),
            false,
            ["Form"],
            null,
            key), false);

    private static ElementLookupResult Password() =>
        new(new ElementSnapshot(
            new NameCandidates("SecretField", null, null, null, null),
            "Edit",
            "pwd",
            "Edit",
            new Bounds(4, 8, 40, 16),
            true,
            ["SecretField", "Dialog"],
            null,
            "pwd"), false);

    private sealed class Harness
    {
        public Harness()
        {
            var typing = new TypingAggregator();
            var blocked = new BlockedAppSignal(value => Blocked.Add(value));
            ClickProbe = new FakeClickProbe(Click("notepad", "notepad"));
            Capturer = new FakeCapturer();
            PointLookup = new FakePointLookup();
            Store = new FakeStore();
            Foreground = new FakeForeground(Window("notepad"));
            Focus = new FakeFocus();
            Clicks = new ClickCaptureProcessor(
                () => SessionPhase.Recording,
                ClickProbe,
                Capturer,
                PointLookup,
                Store,
                _ => { },
                typing: typing,
                blocklist: ProcessBlocklist.Default,
                blocked: blocked);
            Keys = new KeyboardCaptureProcessor(
                () => SessionPhase.Recording,
                Foreground,
                Focus,
                Store,
                typing,
                ProcessBlocklist.Default,
                blocked);
        }

        public FakeClickProbe ClickProbe { get; }

        public FakeCapturer Capturer { get; }

        public FakePointLookup PointLookup { get; }

        public FakeStore Store { get; }

        public FakeForeground Foreground { get; }

        public FakeFocus Focus { get; }

        public ClickCaptureProcessor Clicks { get; }

        public KeyboardCaptureProcessor Keys { get; }

        public List<bool> Blocked { get; } = new();
    }

    private sealed class FakeClickProbe(ClickCaptureContext context) : IClickContextProbe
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

    private sealed class FakePointLookup : IElementLookup
    {
        public int Calls { get; private set; }

        public ElementLookupResult Lookup(int x, int y, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Calls++;
            return ElementLookupResult.Missing;
        }
    }

    private sealed class FakeForeground(ForegroundTarget current) : IForegroundProbe
    {
        public ForegroundTarget Current { get; set; } = current;

        public ForegroundTarget Probe(long foregroundHwnd) => Current;
    }

    private sealed class FakeFocus : IFocusLookup
    {
        public int Calls { get; private set; }

        public ElementLookupResult Next { get; set; } = ElementLookupResult.Missing;

        public ElementLookupResult LookupFocused(TimeSpan timeout, CancellationToken cancellationToken)
        {
            Calls++;
            return Next;
        }
    }

    private sealed class FakeStore : IClickEventStore
    {
        public List<SessionEvent> Events { get; } = new();

        public Task<SessionEvent?> CommitClickAsync(
            SessionEvent sessionEvent,
            ReadOnlyMemory<byte>? newScreenshotPng,
            CancellationToken cancellationToken = default)
        {
            Assert.Null(sessionEvent.Text);
            var stored = sessionEvent with { Index = Events.Count + 1 };
            Events.Add(stored);
            return Task.FromResult<SessionEvent?>(stored);
        }
    }
}
