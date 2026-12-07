using System.Text.Json;
using System.Text.Json.Serialization;

namespace SopRecorder.Core.Session;

/// <summary>
/// Reads and writes <see cref="Bounds"/> as a four-integer JSON array.
/// </summary>
public sealed class BoundsJsonConverter : JsonConverter<Bounds>
{
    public override Bounds Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray)
            throw new JsonException("Bounds must be a JSON array [x, y, width, height].");

        var values = new int[4];
        for (var i = 0; i < 4; i++)
        {
            if (!reader.Read() || reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out values[i]))
                throw new JsonException("Bounds must be a JSON array [x, y, width, height].");
        }

        if (!reader.Read() || reader.TokenType != JsonTokenType.EndArray)
            throw new JsonException("Bounds must be a JSON array [x, y, width, height].");

        return new Bounds(values[0], values[1], values[2], values[3]);
    }

    public override void Write(Utf8JsonWriter writer, Bounds value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        writer.WriteNumberValue(value.X);
        writer.WriteNumberValue(value.Y);
        writer.WriteNumberValue(value.Width);
        writer.WriteNumberValue(value.Height);
        writer.WriteEndArray();
    }
}
