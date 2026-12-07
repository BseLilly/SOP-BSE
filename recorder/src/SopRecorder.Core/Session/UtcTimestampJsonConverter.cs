using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SopRecorder.Core.Session;

/// <summary>
/// ISO-8601 UTC timestamps matching SPEC §6: <c>2026-12-07T16:52:00Z</c> and
/// <c>2026-12-07T16:52:04.120Z</c>. Whole seconds omit the fraction. Milliseconds keep
/// three digits. Finer fractions keep their significant digits. A zoned input is
/// written as UTC.
/// </summary>
public sealed class UtcTimestampJsonConverter : JsonConverter<DateTimeOffset>
{
    public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("Timestamp must be an ISO-8601 string.");

        var text = reader.GetString();
        if (text is null
            || !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value))
            throw new JsonException("Timestamp must be an ISO-8601 string.");

        return value;
    }

    public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(Format(value));
    }

    public static string Format(DateTimeOffset value)
    {
        var utc = value.ToUniversalTime();
        var text = utc.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        var fraction = utc.Ticks % TimeSpan.TicksPerSecond;
        if (fraction == 0)
            return text + "Z";

        if (fraction % TimeSpan.TicksPerMillisecond == 0)
        {
            var milliseconds = fraction / TimeSpan.TicksPerMillisecond;
            return text + "." + milliseconds.ToString("000", CultureInfo.InvariantCulture) + "Z";
        }

        var digits = fraction.ToString("0000000", CultureInfo.InvariantCulture).TrimEnd('0');
        return text + "." + digits + "Z";
    }
}
