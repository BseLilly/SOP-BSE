using System.Globalization;
using System.Text.Json;
using SopRecorder.Core.Coordinates;
using SopRecorder.Core.Session;

namespace SopRecorder.Tests;

public class SessionJsonRoundTripTests
{
    [Fact(DisplayName = "SPEC example round-trip")]
    public void Spec_example_round_trip()
    {
        var example = SpecSessionExample.Read();
        var parsed = SessionJson.Deserialize(example);
        AssertExample(parsed);

        var written = SessionJson.Serialize(parsed);
        using (var document = JsonDocument.Parse(written))
        {
            var first = document.RootElement.GetProperty("events")[0];
            Assert.Equal(JsonValueKind.String, first.GetProperty("type").ValueKind);
            Assert.Equal("click", first.GetProperty("type").GetString());
            Assert.Equal(JsonValueKind.String, first.GetProperty("labelSource").ValueKind);
            Assert.Equal("uia", first.GetProperty("labelSource").GetString());
            Assert.Equal(JsonValueKind.Null, first.GetProperty("text").ValueKind);
            Assert.Equal(JsonValueKind.Array, document.RootElement.GetProperty("machine").GetProperty("monitors")[0].GetProperty("bounds").ValueKind);
            Assert.Equal("2026-12-07T16:52:00Z", document.RootElement.GetProperty("startedAt").GetString());
            Assert.Equal("2026-12-07T16:58:12Z", document.RootElement.GetProperty("endedAt").GetString());
            Assert.Equal("2026-12-07T16:52:04.120Z", first.GetProperty("t").GetString());
        }

        AssertExample(SessionJson.Deserialize(written));
        JsonSemantic.Equal(example, written);
    }

    private static void AssertExample(Session session)
    {
        Assert.Equal(1, session.SchemaVersion);
        Assert.Equal("uuid", session.SessionId);
        Assert.Equal("0.1.0", session.RecorderVersion);
        Assert.Equal(Parse("2026-12-07T16:52:00Z"), session.StartedAt);
        Assert.Equal(Parse("2026-12-07T16:58:12Z"), session.EndedAt);
        Assert.Equal("Windows 11 23H2", session.Machine.Os);

        var monitor = Assert.Single(session.Machine.Monitors);
        Assert.Equal(0, monitor.Id);
        Assert.Equal(new Bounds(0, 0, 2560, 1440), monitor.Bounds);
        Assert.Equal(1.5, monitor.Scale);

        var sessionEvent = Assert.Single(session.Events);
        Assert.Equal(1, sessionEvent.Index);
        Assert.Equal(Parse("2026-12-07T16:52:04.120Z"), sessionEvent.T);
        Assert.Equal(EventType.Click, sessionEvent.Type);
        Assert.Equal("left", sessionEvent.Button);
        Assert.Equal(new ScreenPoint(1204, 388, 0), sessionEvent.Screen);

        Assert.NotNull(sessionEvent.Window);
        Assert.Equal("Journal Entry - SAP Business One", sessionEvent.Window.Title);
        Assert.Equal("SAP Business One.exe", sessionEvent.Window.Process);
        Assert.Equal(new Bounds(0, 0, 1920, 1080), sessionEvent.Window.Bounds);

        Assert.NotNull(sessionEvent.Element);
        Assert.Equal("Post", sessionEvent.Element.Name);
        Assert.Equal("Button", sessionEvent.Element.ControlType);
        Assert.Equal("btnPost", sessionEvent.Element.AutomationId);
        Assert.Equal("Button", sessionEvent.Element.ClassName);
        Assert.Equal(1170, sessionEvent.Element.Bounds.X);
        Assert.Equal(372, sessionEvent.Element.Bounds.Y);
        Assert.Equal(80, sessionEvent.Element.Bounds.Width);
        Assert.Equal(30, sessionEvent.Element.Bounds.Height);
        Assert.False(sessionEvent.Element.IsPassword);
        Assert.Equal(new[] { "Toolbar", "Journal Entry" }, sessionEvent.Element.ParentChain);
        Assert.Equal(LabelSource.Uia, sessionEvent.LabelSource);

        Assert.NotNull(sessionEvent.Shot);
        Assert.Equal("shots/0001.png", sessionEvent.Shot.File);
        Assert.Equal(new PixelPoint(1204, 388), sessionEvent.Shot.Click);
        Assert.Equal(new Bounds(0, 0, 1920, 1080), sessionEvent.Shot.CaptureBounds);
        Assert.Null(sessionEvent.Text);
        Assert.Null(sessionEvent.Keys);

        var screen = sessionEvent.Screen!.Value;
        var relative = ScreenshotCoordinates.ToScreenshotPixel(
            new PixelPoint(screen.X, screen.Y),
            monitor.Bounds,
            monitor.Scale,
            sessionEvent.Shot.CaptureBounds);
        Assert.Equal(sessionEvent.Shot.Click, relative);
    }

    [Theory]
    [InlineData(EventType.Click, "click")]
    [InlineData(EventType.DoubleClick, "doubleClick")]
    [InlineData(EventType.RightClick, "rightClick")]
    [InlineData(EventType.Type, "type")]
    [InlineData(EventType.KeyCombo, "keyCombo")]
    [InlineData(EventType.Select, "select")]
    public void Event_type_serializes_as_spec_string(EventType type, string wire)
    {
        var sessionEvent = RecordingFactory.Click() with { Type = type };
        if (type == EventType.KeyCombo)
            sessionEvent = sessionEvent with { Keys = "F5" };
        var json = SessionJson.SerializeEvent(sessionEvent);
        using var document = JsonDocument.Parse(json);
        Assert.Equal(JsonValueKind.String, document.RootElement.GetProperty("type").ValueKind);
        Assert.Equal(wire, document.RootElement.GetProperty("type").GetString());
        Assert.Equal(type, SessionJson.DeserializeEvent(json).Type);
    }

    [Theory]
    [InlineData(LabelSource.Uia, "uia")]
    [InlineData(LabelSource.Vision, "vision")]
    [InlineData(LabelSource.None, "none")]
    public void Label_source_serializes_as_spec_string(LabelSource labelSource, string wire)
    {
        var json = SessionJson.SerializeEvent(RecordingFactory.Click() with { LabelSource = labelSource });
        using var document = JsonDocument.Parse(json);
        Assert.Equal(wire, document.RootElement.GetProperty("labelSource").GetString());
        Assert.Equal(labelSource, SessionJson.DeserializeEvent(json).LabelSource);
    }

    private static DateTimeOffset Parse(string text) =>
        DateTimeOffset.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}
