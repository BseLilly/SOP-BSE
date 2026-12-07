using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class SessionWriterTests
{
    [Fact(DisplayName = "Atomic write leaves no partial file")]
    public async Task Atomic_write_leaves_no_partial_session_json()
    {
        using var root = new TempSessionRoot();
        var sessionId = RecordingFactory.Id;
        await using (var writer = await RecordingFactory.StartAsync(root.Path, sessionId))
        {
            Assert.Equal(SessionWriter.FolderName(sessionId), Path.GetFileName(writer.SessionDirectory));
            await writer.AppendEventAsync(RecordingFactory.Click());
            await writer.AppendEventAsync(RecordingFactory.Click());

            var session = await writer.StopAsync(RecordingFactory.Ended);
            var sessionPath = Path.Combine(writer.SessionDirectory, SessionWriter.SessionFileName);

            Assert.Equal(RecordingFactory.Ended, session.EndedAt);
            Assert.Equal(new[] { 1, 2 }, session.Events.Select(e => e.Index).ToArray());
            Assert.All(session.Events, e => Assert.Null(e.Text));

            var written = await File.ReadAllTextAsync(sessionPath);
            var loaded = SessionJson.Deserialize(written);
            Assert.Equal(session.SessionId, loaded.SessionId);
            Assert.Equal(session.EndedAt, loaded.EndedAt);
            Assert.Equal(2, loaded.Events.Count);
            Assert.Equal(new[] { 1, 2 }, loaded.Events.Select(e => e.Index).ToArray());
            Assert.Empty(Directory.GetFiles(writer.SessionDirectory, "*.tmp"));
            Assert.DoesNotContain(".tmp", written);
        }

        using var blocked = new TempSessionRoot();
        var blockedWriter = await RecordingFactory.StartAsync(blocked.Path);
        try
        {
            await blockedWriter.AppendEventAsync(RecordingFactory.Click());
            var sessionPath = Path.Combine(blockedWriter.SessionDirectory, SessionWriter.SessionFileName);
            await File.WriteAllTextAsync(sessionPath, "ORIGINAL");

            await Assert.ThrowsAnyAsync<IOException>(() => blockedWriter.StopAsync(RecordingFactory.Ended));

            Assert.Equal("ORIGINAL", await File.ReadAllTextAsync(sessionPath));
            Assert.Empty(Directory.GetFiles(blockedWriter.SessionDirectory, "*.tmp"));
        }
        finally
        {
            await blockedWriter.DisposeAsync();
        }
    }

    [Fact(DisplayName = "Crash recovery from a truncated events.ndjson")]
    public async Task Crash_recovery_from_truncated_events_ndjson()
    {
        using var root = new TempSessionRoot();
        var writer = await RecordingFactory.StartAsync(root.Path, RecordingFactory.Id);
        var directory = writer.SessionDirectory;
        await writer.AppendEventAsync(RecordingFactory.Click());
        await writer.AppendEventAsync(RecordingFactory.Click());
        await writer.DisposeAsync();

        var sessionPath = Path.Combine(directory, SessionWriter.SessionFileName);
        var logPath = Path.Combine(directory, SessionWriter.EventLogFileName);
        Assert.False(File.Exists(sessionPath));

        await File.AppendAllTextAsync(logPath, "{\"index\":3,\"t\":\"2026-12-07T16:52:09.000Z\",\"type\":\"cli");

        var recovered = await SessionWriter.RecoverAsync(directory);
        Assert.Equal(CrashRecoveryEndedAt.Value, recovered.EndedAt);
        Assert.Null(recovered.EndedAt);
        Assert.Equal("11111111-1111-1111-1111-111111111111", recovered.SessionId);
        Assert.Equal("0.1.0", recovered.RecorderVersion);
        Assert.Equal(RecordingFactory.Started, recovered.StartedAt);
        Assert.Equal(2, recovered.Events.Count);
        Assert.Equal(new[] { 1, 2 }, recovered.Events.Select(e => e.Index).ToArray());
        Assert.All(recovered.Events, e => Assert.Null(e.Text));

        var left = recovered.Machine.Monitors[0];
        Assert.Equal(new Bounds(-1920, 0, 1920, 1080), left.Bounds);
        Assert.Equal(1.25, left.Scale);
        Assert.Equal(1.5, recovered.Machine.Monitors[1].Scale);

        var sessionJson = await File.ReadAllTextAsync(sessionPath);
        var loaded = SessionJson.Deserialize(sessionJson);
        Assert.Equal(2, loaded.Events.Count);
        Assert.Null(loaded.EndedAt);
        Assert.DoesNotContain("\"index\":3", sessionJson);
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));

        await Assert.ThrowsAsync<InvalidOperationException>(() => SessionWriter.RecoverAsync(directory));
    }

    [Fact]
    public async Task Header_only_log_recovers_empty_session()
    {
        using var root = new TempSessionRoot();
        var writer = await RecordingFactory.StartAsync(root.Path, RecordingFactory.Id);
        var directory = writer.SessionDirectory;
        await writer.DisposeAsync();

        var recovered = await SessionWriter.RecoverAsync(directory);
        Assert.Empty(recovered.Events);
        Assert.Null(recovered.EndedAt);
        Assert.Equal(RecordingFactory.Started, recovered.StartedAt);
        Assert.Equal("11111111-1111-1111-1111-111111111111", recovered.SessionId);
    }

    [Fact]
    public async Task Corrupt_middle_line_is_not_dropped()
    {
        using var root = new TempSessionRoot();
        var writer = await RecordingFactory.StartAsync(root.Path);
        var logPath = Path.Combine(writer.SessionDirectory, SessionWriter.EventLogFileName);
        await writer.AppendEventAsync(RecordingFactory.Click());
        await writer.AppendEventAsync(RecordingFactory.Click());
        await writer.DisposeAsync();

        var lines = (await File.ReadAllTextAsync(logPath)).Split('\n').Where(line => line.Length > 0).ToArray();
        await File.WriteAllTextAsync(logPath, string.Join('\n', lines[0], "{not-json", lines[1], lines[2]) + "\n");

        await Assert.ThrowsAsync<InvalidDataException>(() => SessionWriter.RecoverAsync(writer.SessionDirectory));
        Assert.False(File.Exists(Path.Combine(writer.SessionDirectory, SessionWriter.SessionFileName)));
    }

    [Fact]
    public async Task Append_rejects_non_null_text()
    {
        using var root = new TempSessionRoot();
        var secret = new string('x', 32);
        string logPath;
        await using (var writer = await RecordingFactory.StartAsync(root.Path))
        {
            var rejected = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                writer.AppendEventAsync(RecordingFactory.Click() with { Text = secret }));
            Assert.Equal(TypedText.RejectionMessage, rejected.Message);
            Assert.DoesNotContain(secret, rejected.Message);

            var serialize = Assert.Throws<InvalidOperationException>(() =>
                SessionJson.SerializeEvent(RecordingFactory.Click() with { Text = secret }));
            Assert.DoesNotContain(secret, serialize.Message);

            var stored = await writer.AppendEventAsync(RecordingFactory.Click());
            Assert.Equal(1, stored.Index);
            Assert.Null(stored.Text);
            logPath = Path.Combine(writer.SessionDirectory, SessionWriter.EventLogFileName);
        }

        // File.ReadAllText opens with FileShare.Read, which Windows refuses while a writer
        // still holds the log. The handle is closed above.
        var log = await File.ReadAllTextAsync(logPath);
        Assert.DoesNotContain(secret, log);
        Assert.Contains("\"text\":null", log, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Recover_strips_typed_text_from_session_json()
    {
        using var root = new TempSessionRoot();
        var writer = await RecordingFactory.StartAsync(root.Path);
        await writer.AppendEventAsync(RecordingFactory.Click());
        var directory = writer.SessionDirectory;
        await writer.DisposeAsync();

        var secret = new string('q', 24);
        var logPath = Path.Combine(directory, SessionWriter.EventLogFileName);
        var raw = await File.ReadAllTextAsync(logPath);
        Assert.Contains("\"text\":null", raw, StringComparison.Ordinal);
        raw = raw.Replace("\"text\":null", "\"text\":\"" + secret + "\"", StringComparison.Ordinal);
        await File.WriteAllTextAsync(logPath, raw);

        var recovered = await SessionWriter.RecoverAsync(directory);
        Assert.All(recovered.Events, e => Assert.Null(e.Text));

        var sessionJson = await File.ReadAllTextAsync(Path.Combine(directory, SessionWriter.SessionFileName));
        Assert.DoesNotContain(secret, sessionJson);
        Assert.Contains("\"text\":null", sessionJson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Save_screenshot_writes_caller_bytes()
    {
        using var root = new TempSessionRoot();
        await using var writer = await RecordingFactory.StartAsync(root.Path);
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02 };

        var relative = await writer.SaveScreenshotAsync(png);
        Assert.Equal("shots/0001.png", relative);
        Assert.Equal(png, await File.ReadAllBytesAsync(Path.Combine(writer.ShotsDirectory, "0001.png")));

        var second = await writer.SaveScreenshotAsync(new byte[] { 0x09 });
        Assert.Equal("shots/0002.png", second);

        var stored = await writer.AppendEventAsync(RecordingFactory.Click() with
        {
            Shot = new ShotInfo(relative, new PixelPoint(10, 20), new Bounds(0, 0, 800, 600)),
        });
        var session = await writer.StopAsync(RecordingFactory.Ended);
        Assert.Equal("shots/0001.png", stored.Shot!.File);
        Assert.Equal(relative, session.Events[0].Shot!.File);
        Assert.Equal(png, await File.ReadAllBytesAsync(Path.Combine(writer.ShotsDirectory, "0001.png")));
    }
}
