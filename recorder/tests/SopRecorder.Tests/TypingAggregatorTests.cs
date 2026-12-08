using SopRecorder.Core.Capture;
using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class TypingAggregatorTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 16, 52, 4, TimeSpan.Zero);

    [Fact(DisplayName = "Keystrokes in one field are one type event and text is null")]
    public async Task Several_keystrokes_become_one_type_event_without_text()
    {
        var aggregator = new TypingAggregator();
        Assert.Null(aggregator.NoteTyping(T0, Field("a", "Title"), focusResolved: true));
        Assert.Null(aggregator.NoteTyping(T0.AddMilliseconds(40), Field("a", "Title"), focusResolved: true));
        Assert.Null(aggregator.NoteTyping(T0.AddMilliseconds(80), Field("a", "Title"), focusResolved: true));

        var flushed = aggregator.OnPauseOrStop(T0.AddSeconds(1));
        var stored = await Store(flushed);

        Assert.Equal(EventType.Type, stored.Type);
        Assert.Null(stored.Text);
        Assert.Null(stored.Button);
        Assert.Null(stored.Screen);
        Assert.Null(stored.Shot);
        Assert.Equal(T0, stored.T);
        Assert.Equal("Title", stored.Element?.Name);
        Assert.Equal("notepad.exe", stored.Window?.Process);
        Assert.Equal(LabelSource.Uia, stored.LabelSource);

        var json = SessionJson.SerializeEvent(stored);
        Assert.Contains("\"text\":null", json, StringComparison.Ordinal);
        Assert.Contains("\"type\":\"type\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("charCount", json, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "Focus change in the middle flushes the first field")]
    public void Focus_change_flushes_the_field_that_was_left()
    {
        var aggregator = new TypingAggregator();
        Assert.Null(aggregator.NoteTyping(T0, Field("a", "Title"), true));
        Assert.Null(aggregator.NoteTyping(T0.AddMilliseconds(30), Field("a", "Title"), true));

        var first = aggregator.NoteTyping(T0.AddMilliseconds(90), Field("b", "Body"), true);
        var second = aggregator.OnPauseOrStop(T0.AddSeconds(1));

        Assert.NotNull(first);
        Assert.Equal("Title", first.Element?.Name);
        Assert.Equal(T0, first.T);
        Assert.Null(first.Text);
        Assert.NotNull(second);
        Assert.Equal("Body", second.Element?.Name);
        Assert.Equal(T0.AddMilliseconds(90), second.T);
        Assert.Null(second.Text);
    }

    [Fact(DisplayName = "A click flushes typing")]
    public void Click_flushes_the_open_field()
    {
        var aggregator = new TypingAggregator();
        aggregator.NoteTyping(T0, Field("a", "Title"), true);
        var flushed = aggregator.OnClick(T0.AddSeconds(1));
        Assert.NotNull(flushed);
        Assert.Equal(EventType.Type, flushed.Type);
        Assert.Null(flushed.Text);
        Assert.Null(aggregator.OnClick(T0.AddSeconds(2)));
    }

    [Fact(DisplayName = "Enter flushes typing")]
    public void Enter_flushes_the_open_field()
    {
        var aggregator = new TypingAggregator();
        aggregator.NoteTyping(T0, Field("a", "Title"), true);
        var flushed = aggregator.OnEnterOrTab(T0.AddMilliseconds(200));
        Assert.NotNull(flushed);
        Assert.Null(flushed.Text);
        Assert.Equal(T0, flushed.T);
    }

    [Fact(DisplayName = "Tab flushes typing")]
    public void Tab_flushes_the_open_field()
    {
        var aggregator = new TypingAggregator();
        aggregator.NoteTyping(T0, Field("a", "Title"), true);
        Assert.NotNull(aggregator.OnEnterOrTab(T0.AddMilliseconds(200)));
        Assert.Null(aggregator.OnEnterOrTab(T0.AddMilliseconds(400)));
    }

    [Fact(DisplayName = "Three seconds of idle flushes typing")]
    public void Idle_flushes_at_three_seconds()
    {
        var aggregator = new TypingAggregator();
        aggregator.NoteTyping(T0, Field("a", "Title"), true);
        aggregator.NoteTyping(T0.AddSeconds(1), Field("a", "Title"), true);

        Assert.Null(aggregator.FlushIfIdle(T0.AddSeconds(1).AddMilliseconds(2999)));
        var flushed = aggregator.FlushIfIdle(T0.AddSeconds(4));
        Assert.NotNull(flushed);
        Assert.Null(flushed.Text);
        Assert.Equal(T0, flushed.T);
        Assert.Null(aggregator.FlushIfIdle(T0.AddSeconds(8)));
    }

    [Fact(DisplayName = "Pause flushes typing")]
    public void Pause_flushes_the_open_field()
    {
        var aggregator = new TypingAggregator();
        aggregator.NoteTyping(T0, Field("a", "Title"), true);
        var flushed = aggregator.OnPauseOrStop(T0.AddSeconds(1));
        Assert.NotNull(flushed);
        Assert.Null(flushed.Text);
    }

    [Fact(DisplayName = "Stop flushes typing")]
    public void Stop_flushes_the_open_field()
    {
        var aggregator = new TypingAggregator();
        aggregator.NoteTyping(T0, Field("a", "Title"), true);
        Assert.NotNull(aggregator.OnPauseOrStop(T0.AddSeconds(2)));
    }

    [Fact(DisplayName = "A timed-out focus lookup does not split the field")]
    public void Timeout_keeps_the_open_field()
    {
        var aggregator = new TypingAggregator();
        aggregator.NoteTyping(T0, Field("a", "Title"), true);
        Assert.Null(aggregator.NoteTyping(T0.AddMilliseconds(50), Field("other", "Other"), focusResolved: false));
        var flushed = aggregator.OnPauseOrStop(T0.AddSeconds(1));
        Assert.Equal("Title", flushed?.Element?.Name);
        Assert.Null(flushed?.Text);
    }

    [Fact(DisplayName = "Password field name is blanked and text stays null")]
    public async Task Password_field_name_is_cleared_and_text_is_null()
    {
        var aggregator = new TypingAggregator();
        aggregator.NoteTyping(T0, PasswordField(), true);
        var flushed = aggregator.OnPauseOrStop(T0.AddSeconds(1));
        Assert.NotNull(flushed);
        Assert.Null(flushed.Text);
        Assert.True(flushed.Element?.IsPassword);
        Assert.Null(flushed.Element?.Name);
        Assert.DoesNotContain("SecretField", flushed.Element?.ParentChain ?? []);

        using var root = new TempSessionRoot();
        var writer = await RecordingFactory.StartAsync(root.Path);
        var stored = await writer.AppendEventAsync(flushed);
        var session = await writer.StopAsync(T0.AddMinutes(1));
        var json = await File.ReadAllTextAsync(Path.Combine(writer.SessionDirectory, "session.json"));

        Assert.Null(stored.Text);
        Assert.Null(stored.Element?.Name);
        Assert.True(stored.Element?.IsPassword);
        Assert.Null(session.Events[0].Text);
        Assert.Contains("\"text\":null", json, StringComparison.Ordinal);
        Assert.DoesNotContain("charCount", json, StringComparison.Ordinal);
        Assert.DoesNotContain("SecretField", json, StringComparison.Ordinal);
    }

    private static async Task<SessionEvent> Store(SessionEvent? sessionEvent)
    {
        Assert.NotNull(sessionEvent);
        using var root = new TempSessionRoot();
        var writer = await RecordingFactory.StartAsync(root.Path);
        return await writer.AppendEventAsync(sessionEvent);
    }

    private static FocusSnapshot Field(string key, string name) => new(
        key,
        new ElementInfo(name, "Edit", "title", "Edit", new Bounds(10, 20, 80, 24), false, ["Form"]),
        LabelSource.Uia,
        new WindowInfo("Untitled - Notepad", "notepad.exe", new Bounds(0, 0, 800, 600)));

    private static FocusSnapshot PasswordField() => new(
        "pwd",
        new ElementInfo("SecretField", "Edit", "pwd", "Edit", new Bounds(10, 40, 80, 24), true, ["SecretField", "Dialog"]),
        LabelSource.Uia,
        new WindowInfo("Sign in", "notepad.exe", new Bounds(0, 0, 400, 300)));
}
