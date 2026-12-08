using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class KeyComboPersistenceTests
{
    [Fact(DisplayName = "A keyCombo round-trips through the writer, recovery, and session.json")]
    public async Task Key_combo_round_trips()
    {
        using var root = new TempSessionRoot();
        var writer = await RecordingFactory.StartAsync(root.Path, RecordingFactory.Id);
        var directory = writer.SessionDirectory;
        var stored = await writer.AppendEventAsync(Combo("Ctrl+S"));
        Assert.Equal(1, stored.Index);
        Assert.Equal("Ctrl+S", stored.Keys);
        Assert.Null(stored.Text);

        await writer.DisposeAsync();
        var recovered = await SessionWriter.RecoverAsync(directory);
        var recoveredEvent = Assert.Single(recovered.Events);
        Assert.Equal(EventType.KeyCombo, recoveredEvent.Type);
        Assert.Equal("Ctrl+S", recoveredEvent.Keys);
        Assert.Null(recoveredEvent.Text);

        File.Delete(Path.Combine(directory, SessionWriter.SessionFileName));
        var again = await RecordingFactory.StartAsync(root.Path);
        try
        {
            await again.AppendEventAsync(Combo("Ctrl+Shift+N"));
            await again.AppendEventAsync(Combo("F5"));
            await again.AppendEventAsync(Combo("Alt+F4"));
            var session = await again.StopAsync(RecordingFactory.Ended);
            Assert.Equal(new[] { "Ctrl+Shift+N", "F5", "Alt+F4" }, session.Events.Select(item => item.Keys).ToArray());
            Assert.All(session.Events, item => Assert.Null(item.Text));

            var json = await File.ReadAllTextAsync(Path.Combine(again.SessionDirectory, SessionWriter.SessionFileName));
            var log = await File.ReadAllTextAsync(Path.Combine(directory, SessionWriter.EventLogFileName));
            Assert.Contains("\"keys\":\"Ctrl+S\"", log, StringComparison.Ordinal);
            Assert.DoesNotContain("\\u002B", log, StringComparison.Ordinal);
            Assert.Contains("\"keys\":\"Ctrl+Shift+N\"", json, StringComparison.Ordinal);
            Assert.Contains("\"keys\":\"F5\"", json, StringComparison.Ordinal);
            Assert.Contains("\"keys\":\"Alt+F4\"", json, StringComparison.Ordinal);
            Assert.Contains("\"text\":null", json, StringComparison.Ordinal);
            Assert.DoesNotContain("\"text\":\"", json, StringComparison.Ordinal);
        }
        finally
        {
            await again.DisposeAsync();
        }
    }

    [Fact(DisplayName = "keys on a non-keyCombo event is rejected")]
    public async Task Keys_on_a_click_are_rejected()
    {
        using var root = new TempSessionRoot();
        var writer = await RecordingFactory.StartAsync(root.Path);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            writer.AppendEventAsync(RecordingFactory.Click() with { Keys = "Ctrl+S" }));
        Assert.Equal(ComboKeys.RejectionMessage, error.Message);
        await writer.DisposeAsync();
    }

    [Theory(DisplayName = "A bare character or a shifted letter is not keys")]
    [InlineData("A")]
    [InlineData("Shift+A")]
    [InlineData("Shift+1")]
    [InlineData("1")]
    [InlineData("Shift+Ctrl+S")]
    public async Task Invalid_shortcuts_are_rejected(string keys)
    {
        using var root = new TempSessionRoot();
        var writer = await RecordingFactory.StartAsync(root.Path);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => writer.AppendEventAsync(Combo(keys)));
        Assert.Equal(ComboKeys.RejectionMessage, error.Message);
        Assert.False(ComboKeys.IsValid(keys));
        await writer.DisposeAsync();
    }

    [Fact(DisplayName = "text on a keyCombo is rejected")]
    public async Task Text_on_a_key_combo_is_rejected()
    {
        using var root = new TempSessionRoot();
        var writer = await RecordingFactory.StartAsync(root.Path);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            writer.AppendEventAsync(Combo("Ctrl+S") with { Text = "Ctrl+S" }));
        Assert.Equal(TypedText.RejectionMessage, error.Message);
        Assert.DoesNotContain("Ctrl+S", error.Message, StringComparison.Ordinal);
        await writer.DisposeAsync();
    }

    [Fact(DisplayName = "Recovery rejects a click that carries keys and a keyCombo without a shortcut")]
    public async Task Recovery_rejects_invalid_keys()
    {
        using var root = new TempSessionRoot();
        var writer = await RecordingFactory.StartAsync(root.Path);
        var directory = writer.SessionDirectory;
        await writer.AppendEventAsync(RecordingFactory.Click());
        await writer.DisposeAsync();

        var logPath = Path.Combine(directory, SessionWriter.EventLogFileName);
        await File.AppendAllTextAsync(logPath, ClickWithKeysLine());
        await Assert.ThrowsAsync<InvalidOperationException>(() => SessionWriter.RecoverAsync(directory));

        var text = await File.ReadAllTextAsync(logPath);
        var kept = text.Replace(ClickWithKeysLine(), "", StringComparison.Ordinal);
        await File.WriteAllTextAsync(logPath, kept);
        await File.AppendAllTextAsync(logPath, KeyComboWithoutShortcutLine());
        await Assert.ThrowsAsync<InvalidOperationException>(() => SessionWriter.RecoverAsync(directory));
    }

    private static SessionEvent Combo(string keys) => new(
        0,
        RecordingFactory.Started,
        EventType.KeyCombo,
        null,
        null,
        new WindowInfo("Untitled - Notepad", "notepad.exe", new Bounds(0, 0, 800, 600)),
        null,
        LabelSource.None,
        null,
        null,
        keys);

    private static string ClickWithKeysLine() =>
        "{\"index\":2,\"t\":\"2026-12-07T16:52:05.000Z\",\"type\":\"click\",\"button\":\"left\",\"screen\":null,\"window\":null,\"element\":null,\"labelSource\":\"none\",\"shot\":null,\"text\":null,\"keys\":\"Ctrl+S\"}\n";

    private static string KeyComboWithoutShortcutLine() =>
        "{\"index\":2,\"t\":\"2026-12-07T16:52:05.000Z\",\"type\":\"keyCombo\",\"button\":null,\"screen\":null,\"window\":null,\"element\":null,\"labelSource\":\"none\",\"shot\":null,\"text\":null,\"keys\":\"A\"}\n";
}
