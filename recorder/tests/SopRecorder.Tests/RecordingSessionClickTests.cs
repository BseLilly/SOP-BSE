using SopRecorder.Core.Capture;
using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class RecordingSessionClickTests
{
    [Fact(DisplayName = "Paused session writes no click and no screenshot")]
    public async Task Paused_commit_writes_nothing()
    {
        using var root = new TempSessionRoot();
        await using var session = new RecordingSession();
        await session.RecordAsync(root.Path, Guid.NewGuid(), "0.1.0", RecordingFactory.Started, RecordingFactory.Machine());
        var directory = session.SessionDirectory!;
        var logPath = Path.Combine(directory, SessionWriter.EventLogFileName);

        var click = Event();
        var stored = await session.CommitClickAsync(click, new byte[] { 1, 2, 3, 4 });
        Assert.NotNull(stored);
        Assert.Equal(1, stored.Index);
        Assert.Equal("shots/0001.png", stored.Shot?.File);
        Assert.Null(stored.Text);
        Assert.True(File.Exists(Path.Combine(directory, "shots", "0001.png")));

        var pausedLog = ReadShared(logPath);
        await session.PauseAsync();
        var rejected = await session.CommitClickAsync(Event(), new byte[] { 9, 9, 9 });
        Assert.Null(rejected);
        Assert.Equal(pausedLog, ReadShared(logPath));
        Assert.Single(Directory.GetFiles(Path.Combine(directory, "shots")));

        await session.ResumeAsync();
        var second = await session.CommitClickAsync(Event(), new byte[] { 5, 6 });
        Assert.NotNull(second);
        Assert.Equal(2, second.Index);

        var stopped = await session.StopAsync(RecordingFactory.Ended);
        Assert.Equal(2, stopped.Events.Count);
        Assert.All(stopped.Events, item => Assert.Null(item.Text));
        var json = await File.ReadAllTextAsync(Path.Combine(directory, SessionWriter.SessionFileName));
        Assert.Contains("\"text\":null", json, StringComparison.Ordinal);
        Assert.DoesNotContain("typed-secret", json, StringComparison.Ordinal);
    }

    [Fact(DisplayName = "No events while paused, through the processor and the session")]
    public async Task Processor_does_not_append_while_paused()
    {
        using var root = new TempSessionRoot();
        await using var session = new RecordingSession();
        await session.RecordAsync(root.Path, Guid.NewGuid(), "0.1.0", RecordingFactory.Started, RecordingFactory.Machine());

        var capturer = new CountingCapturer();
        var processor = new ClickCaptureProcessor(
            () => session.Phase,
            new FixedProbe(),
            capturer,
            new EmptyLookup(),
            session,
            _ => { },
            DoubleClickPolicy.Default);

        var t0 = RecordingFactory.Started.AddSeconds(4);
        await processor.HandleAsync(new RawMouseInput(120, 40, MouseMessageMap.LeftDown, t0, 10));
        await session.PauseAsync();
        await processor.HandleAsync(new RawMouseInput(130, 50, MouseMessageMap.LeftDown, t0.AddMilliseconds(400), 10));
        var stopped = await session.StopAsync(RecordingFactory.Ended);

        Assert.Equal(1, capturer.Calls);
        Assert.Single(stopped.Events);
        Assert.Equal(LabelSource.None, stopped.Events[0].LabelSource);
        Assert.Equal("explorer.exe", stopped.Events[0].Window?.Process);
        Assert.Null(stopped.Events[0].Text);
        Assert.NotNull(stopped.Events[0].Shot);
    }

    private static SessionEvent Event() => new(
        0,
        RecordingFactory.Started,
        EventType.Click,
        "left",
        new ScreenPoint(10, 10, 0),
        new WindowInfo("Notes", "notepad.exe", new Bounds(0, 0, 100, 80)),
        null,
        LabelSource.None,
        new ShotInfo(string.Empty, new PixelPoint(10, 10), new Bounds(0, 0, 100, 80)),
        null);

    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private sealed class FixedProbe : IClickContextProbe
    {
        public ClickCaptureContext Probe(int x, int y, long foregroundHwnd) => new(
            15,
            4,
            "explorer",
            "Program Manager",
            new Bounds(0, 0, 800, 600),
            false,
            true,
            new Bounds(0, 0, 800, 600),
            0,
            1,
            new Bounds(0, 0, 800, 600),
            0);
    }

    private sealed class CountingCapturer : IWindowCapturer
    {
        public int Calls { get; private set; }

        public byte[] CapturePng(Bounds bounds)
        {
            Calls++;
            return new byte[] { 1, 2, 3, 4 };
        }
    }

    private sealed class EmptyLookup : IElementLookup
    {
        public ElementLookupResult Lookup(int x, int y, TimeSpan timeout, CancellationToken cancellationToken) =>
            ElementLookupResult.Missing;
    }
}
