using System.Text.Json.Serialization;

namespace SopRecorder.Core.Session;

/// <summary>
/// <c>events[].type</c> (SPEC §6). Wire values are the member names below, not the C# identifiers.
/// </summary>
public enum EventType
{
    [JsonStringEnumMemberName("click")]
    Click,

    [JsonStringEnumMemberName("doubleClick")]
    DoubleClick,

    [JsonStringEnumMemberName("rightClick")]
    RightClick,

    [JsonStringEnumMemberName("type")]
    Type,

    [JsonStringEnumMemberName("keyCombo")]
    KeyCombo,

    [JsonStringEnumMemberName("select")]
    Select,
}
