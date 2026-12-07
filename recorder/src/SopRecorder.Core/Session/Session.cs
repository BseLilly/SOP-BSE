using System.Text.Json.Serialization;

namespace SopRecorder.Core.Session;

/// <summary>
/// The <c>session.json</c> document (SPEC §6), schema version <see cref="CurrentSchemaVersion"/>.
/// </summary>
public sealed record Session(
    int SchemaVersion,
    string SessionId,
    string RecorderVersion,
    [property: JsonConverter(typeof(UtcTimestampJsonConverter))] DateTimeOffset StartedAt,
    [property: JsonConverter(typeof(UtcTimestampJsonConverter))] DateTimeOffset? EndedAt,
    MachineInfo Machine,
    IReadOnlyList<SessionEvent> Events)
{
    public const int CurrentSchemaVersion = 1;
}
