using System.Globalization;
using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

internal static class RecordingFactory
{
    public static readonly Guid Id = Guid.Parse("11111111-1111-1111-1111-111111111111");

    public static readonly DateTimeOffset Started = Parse("2026-12-07T16:52:00Z");

    public static readonly DateTimeOffset Ended = Parse("2026-12-07T16:58:12Z");

    public static MachineInfo Machine() => new(
        "Windows 11 23H2",
        new MonitorInfo[]
        {
            new(0, new Bounds(-1920, 0, 1920, 1080), 1.25),
            new(1, new Bounds(0, 0, 2560, 1440), 1.5),
        });

    public static SessionEvent Click() => new(
        Index: 0,
        T: Parse("2026-12-07T16:52:04.120Z"),
        Type: EventType.Click,
        Button: "left",
        Screen: new ScreenPoint(100, 80, 1),
        Window: new WindowInfo("Notes", "notepad.exe", new Bounds(0, 0, 800, 600)),
        Element: new ElementInfo("Save", "Button", "btnSave", "Button", new Bounds(40, 40, 80, 24), false, new[] { "Menu" }),
        LabelSource: LabelSource.Uia,
        Shot: null,
        Text: null);

    public static Task<SessionWriter> StartAsync(string root, Guid? sessionId = null) =>
        SessionWriter.StartAsync(root, sessionId ?? Guid.NewGuid(), "0.1.0", Started, Machine());

    private static DateTimeOffset Parse(string text) =>
        DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
