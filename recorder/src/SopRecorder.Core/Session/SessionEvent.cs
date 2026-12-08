using System.Text.Json.Serialization;

namespace SopRecorder.Core.Session;

/// <summary>
/// One <c>events[]</c> object. <see cref="Text"/> is always null in a file this recorder writes.
/// <see cref="Keys"/> is set only on a <see cref="EventType.KeyCombo"/> event.
/// </summary>
public sealed record SessionEvent(
    int Index,
    [property: JsonConverter(typeof(UtcTimestampJsonConverter))] DateTimeOffset T,
    EventType Type,
    string? Button,
    ScreenPoint? Screen,
    WindowInfo? Window,
    ElementInfo? Element,
    LabelSource LabelSource,
    ShotInfo? Shot,
    string? Text,
    [property: JsonConverter(typeof(ShortcutJsonConverter))] string? Keys = null);
