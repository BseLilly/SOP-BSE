using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class RecoveryScanTests
{
    [Fact(DisplayName = "Recovery scan skips folders that already have session.json")]
    public void Recovery_scan_skips_folders_that_already_have_session_json()
    {
        using var root = new TempSessionRoot();
        var needs = Path.Combine(root.Path, "session-needs");
        var both = Path.Combine(root.Path, "session-both");
        var finished = Path.Combine(root.Path, "session-finished");
        var empty = Path.Combine(root.Path, "session-empty");
        var nested = Path.Combine(root.Path, "session-nest", "inner");

        Directory.CreateDirectory(needs);
        Directory.CreateDirectory(both);
        Directory.CreateDirectory(finished);
        Directory.CreateDirectory(empty);
        Directory.CreateDirectory(nested);
        File.WriteAllText(Path.Combine(root.Path, "events.ndjson"), "not-a-folder");

        File.WriteAllText(Path.Combine(needs, SessionWriter.EventLogFileName), "log");
        File.WriteAllText(Path.Combine(both, SessionWriter.EventLogFileName), "log");
        File.WriteAllText(Path.Combine(both, SessionWriter.SessionFileName), "KEEP");
        File.WriteAllText(Path.Combine(finished, SessionWriter.SessionFileName), "done");
        File.WriteAllText(Path.Combine(nested, SessionWriter.EventLogFileName), "log");

        var selected = RecoveryScan.FoldersNeedingRecovery(root.Path);

        Assert.Equal(new[] { needs }, selected);
        Assert.False(RecoveryScan.NeedsRecovery(both));
        Assert.False(RecoveryScan.NeedsRecovery(finished));
        Assert.False(RecoveryScan.NeedsRecovery(empty));
        Assert.True(RecoveryScan.NeedsRecovery(needs));
        Assert.Equal("KEEP", File.ReadAllText(Path.Combine(both, SessionWriter.SessionFileName)));
    }

    [Fact]
    public void Missing_sessions_root_selects_nothing()
    {
        var missing = Path.Combine(Path.GetTempPath(), "sop-missing-" + Guid.NewGuid().ToString("N"));
        Assert.Empty(RecoveryScan.FoldersNeedingRecovery(missing));
        Assert.Empty(RecoveryScan.FoldersNeedingRecovery(" "));
    }

    [Fact(DisplayName = "Startup recovery writes session.json only for selected folders")]
    public async Task Startup_recovery_writes_session_json_only_for_selected_folders()
    {
        using var root = new TempSessionRoot();

        var writer = await RecordingFactory.StartAsync(root.Path, RecordingFactory.Id);
        var crashed = writer.SessionDirectory;
        await writer.AppendEventAsync(RecordingFactory.Click());
        await writer.DisposeAsync();
        Assert.False(File.Exists(Path.Combine(crashed, SessionWriter.SessionFileName)));

        var keptDir = Path.Combine(root.Path, "session-already-closed");
        Directory.CreateDirectory(keptDir);
        var keptPath = Path.Combine(keptDir, SessionWriter.SessionFileName);
        await File.WriteAllTextAsync(keptPath, "KEEP");
        await File.WriteAllTextAsync(Path.Combine(keptDir, SessionWriter.EventLogFileName), "header");

        var corruptDir = Path.Combine(root.Path, "session-corrupt");
        Directory.CreateDirectory(corruptDir);
        await File.WriteAllTextAsync(Path.Combine(corruptDir, SessionWriter.EventLogFileName), "not-json\n");

        var failures = await RecoveryScan.RecoverPendingAsync(root.Path);

        var recovered = SessionJson.Deserialize(await File.ReadAllTextAsync(Path.Combine(crashed, SessionWriter.SessionFileName)));
        Assert.Null(recovered.EndedAt);
        Assert.Equal(CrashRecoveryEndedAt.Value, recovered.EndedAt);
        Assert.Single(recovered.Events);
        Assert.Null(recovered.Events[0].Text);

        Assert.Equal("KEEP", await File.ReadAllTextAsync(keptPath));
        Assert.False(File.Exists(Path.Combine(corruptDir, SessionWriter.SessionFileName)));
        var failure = Assert.Single(failures);
        Assert.Equal(corruptDir, failure.SessionDirectory);
        Assert.False(string.IsNullOrWhiteSpace(failure.Message));
    }
}
