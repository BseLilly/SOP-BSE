using System.Text.Json.Serialization;

namespace SopRecorder.Core.Session;

/// <summary>
/// <c>events[].labelSource</c> (SPEC §6).
/// </summary>
public enum LabelSource
{
    [JsonStringEnumMemberName("uia")]
    Uia,

    [JsonStringEnumMemberName("vision")]
    Vision,

    [JsonStringEnumMemberName("none")]
    None,
}
