using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class RecordingSessionTests
{
    [Fact(DisplayName = "Stop writes session.json with zero events")]
    public async Task Stop_writes_session_json_with_zero_events()
    {
        using var root = new TempSessionRoot();
        var id = Guid.Parse("22222222-2222-2222-2222-222222222222");
        await using var session = new RecordingSession();

        await session.RecordAsync(root.Path, id, "0.1.0", RecordingFactory.Started, RecordingFactory.Machine());
        var directory = session.SessionDirectory;
        Assert.NotNull(directory);
        Assert.Equal(SessionPhase.Recording, session.Phase);
        Assert.False(File.Exists(Path.Combine(directory, SessionWriter.SessionFileName)));

        var logPath = Path.Combine(directory, SessionWriter.EventLogFileName);
        var logBeforePause = ReadShared(logPath);
        await session.PauseAsync();
        Assert.Equal(SessionPhase.Paused, session.Phase);
        await session.ResumeAsync();
        Assert.Equal(SessionPhase.Recording, session.Phase);
        var logAfterResume = ReadShared(logPath);
        Assert.Equal(logBeforePause, logAfterResume);
        Assert.False(File.Exists(Path.Combine(directory, SessionWriter.SessionFileName)));

        await session.PauseAsync();
        var stopped = await session.StopAsync(RecordingFactory.Ended);

        Assert.Equal(SessionPhase.Idle, session.Phase);
        Assert.Null(session.SessionDirectory);
        Assert.Equal(RecordingFactory.Ended, stopped.EndedAt);
        Assert.Empty(stopped.Events);
        Assert.Equal(id.ToString("D"), stopped.SessionId);

        var sessionPath = Path.Combine(directory, SessionWriter.SessionFileName);
        var written = await File.ReadAllTextAsync(sessionPath);
        var loaded = SessionJson.Deserialize(written);
        Assert.Empty(loaded.Events);
        Assert.Equal(RecordingFactory.Ended, loaded.EndedAt);
        Assert.Equal(RecordingFactory.Started, loaded.StartedAt);
        Assert.DoesNotContain("pause", written, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("pause", System.Text.Encoding.UTF8.GetString(logAfterResume), StringComparison.OrdinalIgnoreCase);
        Assert.All(loaded.Events, e => Assert.Null(e.Text));
    }

    private static byte[] ReadShared(string path)
    {
        // The writer keeps events.ndjson open with FileShare.Read. A reader has to
        // allow that write handle or Windows returns a sharing violation.
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    [Fact(DisplayName = "Invalid transitions do not open another session")]
    public async Task Invalid_transitions_do_not_open_another_session()
    {
        using var root = new TempSessionRoot();
        await using var session = new RecordingSession();
        var id = Guid.Parse("33333333-3333-3333-3333-333333333333");

        await Assert.ThrowsAsync<InvalidOperationException>(() => session.PauseAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.ResumeAsync());
        await Assert.ThrowsAsync<InvalidOperationException>(() => session.StopAsync(RecordingFactory.Ended));
        Assert.Equal(SessionPhase.Idle, session.Phase);
        Assert.Empty(Directory.GetDirectories(root.Path));

        await session.RecordAsync(root.Path, id, "0.1.0", RecordingFactory.Started, RecordingFactory.Machine());
        var directory = session.SessionDirectory;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            session.RecordAsync(root.Path, Guid.NewGuid(), "0.1.0", RecordingFactory.Started, RecordingFactory.Machine()));

        Assert.Equal(SessionPhase.Recording, session.Phase);
        Assert.Equal(directory, session.SessionDirectory);
        Assert.Single(Directory.GetDirectories(root.Path));
    }

    [Fact]
    public async Task Failed_start_stays_idle()
    {
        using var root = new TempSessionRoot();
        var blockingFile = Path.Combine(root.Path, "not-a-directory");
        await File.WriteAllTextAsync(blockingFile, "x");
        await using var session = new RecordingSession();

        await Assert.ThrowsAnyAsync<IOException>(() =>
            session.RecordAsync(blockingFile, Guid.NewGuid(), "0.1.0", RecordingFactory.Started, RecordingFactory.Machine()));

        Assert.Equal(SessionPhase.Idle, session.Phase);
        Assert.Null(session.SessionDirectory);
    }
}
