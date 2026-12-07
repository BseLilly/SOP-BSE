using System.Text.Json.Serialization;

namespace SopRecorder.Core.Session;

/// <summary>
/// One <c>events[]</c> object. <see cref="Text"/> exists because SPEC §6 has the field.
/// <see cref="SessionWriter"/> and <see cref="SessionJson"/> refuse to persist a non-null value.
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
    string? Text);
