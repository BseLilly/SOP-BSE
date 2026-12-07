using System.Text.Json.Serialization;

namespace SopRecorder.Core.Session;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never,
    WriteIndented = false,
    PropertyNameCaseInsensitive = false,
    Converters = new[] { typeof(UtcTimestampJsonConverter) })]
[JsonSerializable(typeof(Session))]
[JsonSerializable(typeof(SessionEvent))]
internal partial class SessionJsonContext : JsonSerializerContext
{
}
