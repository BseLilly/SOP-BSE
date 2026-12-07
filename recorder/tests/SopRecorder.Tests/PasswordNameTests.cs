using SopRecorder.Core.Capture;
using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class PasswordNameTests
{
    public static IEnumerable<object[]> FallbackSources()
    {
        yield return Source("pw-from-uia-name", new NameCandidates("pw-from-uia-name", "other-legacy", "other-help", "other-label", "other-child"));
        yield return Source("pw-from-legacy", new NameCandidates(null, "pw-from-legacy", "other-help", "other-label", "other-child"));
        yield return Source("pw-from-help", new NameCandidates(null, " ", "pw-from-help", "other-label", "other-child"));
        yield return Source("pw-from-labeled-by", new NameCandidates(null, null, null, "pw-from-labeled-by", "other-child"));
        yield return Source("pw-from-child", new NameCandidates("", null, "  ", null, "pw-from-child"));
    }

    [Theory(DisplayName = "Password name is null for every fallback source")]
    [MemberData(nameof(FallbackSources))]
    public async Task Each_fallback_is_cleared_when_password(string secret, NameCandidates candidates)
    {
        var (resolved, source) = ElementLabel.From(Snapshot(candidates, isPassword: true, secret));
        Assert.Equal(LabelSource.Uia, source);
        Assert.NotNull(resolved);
        Assert.Equal(secret, resolved.Name);
        Assert.Contains(secret, resolved.ParentChain);

        using var root = new TempSessionRoot();
        string directory;
        await using (var writer = await RecordingFactory.StartAsync(root.Path))
        {
            directory = writer.SessionDirectory;
            var stored = await writer.AppendEventAsync(Event(resolved));
            Assert.Null(stored.Element?.Name);
            Assert.Equal(true, stored.Element?.IsPassword);
            Assert.Equal(new[] { "Sign in dialog" }, stored.Element?.ParentChain);
            Assert.Equal("Edit", stored.Element?.ControlType);

            var session = await writer.StopAsync(RecordingFactory.Ended);
            Assert.Null(session.Events[0].Element?.Name);
            Assert.Equal(new[] { "Sign in dialog" }, session.Events[0].Element?.ParentChain);
        }

        var ndjson = await File.ReadAllTextAsync(Path.Combine(directory, SessionWriter.EventLogFileName));
        var sessionJson = await File.ReadAllTextAsync(Path.Combine(directory, SessionWriter.SessionFileName));
        Assert.DoesNotContain(secret, ndjson, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, sessionJson, StringComparison.Ordinal);
        Assert.Contains("\"name\":null", ndjson, StringComparison.Ordinal);
        Assert.Contains("\"name\":null", sessionJson, StringComparison.Ordinal);
        Assert.Contains("\"isPassword\":true", sessionJson, StringComparison.Ordinal);
        Assert.Contains("Sign in dialog", sessionJson, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "Edit name is kept when isPassword is false")]
    public async Task Non_password_edit_keeps_its_name()
    {
        const string name = "EditLabelKept";
        var (resolved, _) = ElementLabel.From(Snapshot(
            new NameCandidates(name, "other-legacy", null, null, null),
            isPassword: false,
            name));
        Assert.Equal(name, resolved?.Name);

        using var root = new TempSessionRoot();
        string directory;
        await using (var writer = await RecordingFactory.StartAsync(root.Path))
        {
            directory = writer.SessionDirectory;
            var stored = await writer.AppendEventAsync(Event(resolved!));
            Assert.Equal(name, stored.Element?.Name);
            Assert.Equal(false, stored.Element?.IsPassword);
            await writer.StopAsync(RecordingFactory.Ended);
        }

        var ndjson = await File.ReadAllTextAsync(Path.Combine(directory, SessionWriter.EventLogFileName));
        var sessionJson = await File.ReadAllTextAsync(Path.Combine(directory, SessionWriter.SessionFileName));
        Assert.Contains(name, ndjson, StringComparison.Ordinal);
        Assert.Contains(name, sessionJson, StringComparison.Ordinal);
        Assert.Contains("\"isPassword\":false", sessionJson, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "Crash recovery blanks a password name")]
    public async Task Recovery_blanks_a_password_name()
    {
        const string secret = "pw-planted-in-log";
        using var root = new TempSessionRoot();
        var writer = await RecordingFactory.StartAsync(root.Path);
        var directory = writer.SessionDirectory;
        await writer.DisposeAsync();

        var planted = Event(new ElementInfo(
            secret,
            "Edit",
            "pwd",
            "Edit",
            new Bounds(1, 2, 3, 4),
            true,
            new[] { secret, "Sign in dialog" }));
        var line = SessionJson.SerializeEvent(planted with { Index = 1 });
        Assert.Contains(secret, line, StringComparison.Ordinal);
        await File.AppendAllTextAsync(Path.Combine(directory, SessionWriter.EventLogFileName), line + "\n");

        var recovered = await SessionWriter.RecoverAsync(directory);
        Assert.Null(recovered.Events[0].Element?.Name);
        Assert.Equal(true, recovered.Events[0].Element?.IsPassword);
        Assert.Equal(new[] { "Sign in dialog" }, recovered.Events[0].Element?.ParentChain);
        Assert.Equal("Edit", recovered.Events[0].Element?.ControlType);

        var sessionJson = await File.ReadAllTextAsync(Path.Combine(directory, SessionWriter.SessionFileName));
        Assert.DoesNotContain(secret, sessionJson, StringComparison.Ordinal);
        Assert.Contains("\"name\":null", sessionJson, StringComparison.Ordinal);
        Assert.Contains("Sign in dialog", sessionJson, StringComparison.Ordinal);
    }

    private static object[] Source(string secret, NameCandidates candidates) => new object[] { secret, candidates };

    private static ElementSnapshot Snapshot(NameCandidates candidates, bool isPassword, string ownName) => new(
        candidates,
        "Edit",
        "pwd",
        "Edit",
        new Bounds(1, 2, 3, 4),
        isPassword,
        new string?[] { ownName, "Sign in dialog" },
        null);

    private static SessionEvent Event(ElementInfo element) => RecordingFactory.Click() with { Element = element };
}
