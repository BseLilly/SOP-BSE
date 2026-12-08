using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SopRecorder.Core.Session;

/// <summary>
/// Writes a shortcut with a literal <c>+</c>. The default encoder would store <c>Ctrl+S</c>
/// as <c>Ctrl\u002BS</c>, which is the same value but not what a person looks for in the log.
/// </summary>
public sealed class ShortcutJsonConverter : JsonConverter<string>
{
    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.GetString();

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
    {
        var json = new StringBuilder(value.Length + 2);
        json.Append('"');
        foreach (var character in value)
        {
            switch (character)
            {
                case '\\':
                    json.Append("\\\\");
                    break;
                case '"':
                    json.Append("\\\"");
                    break;
                case '\n':
                    json.Append("\\n");
                    break;
                case '\r':
                    json.Append("\\r");
                    break;
                case '\t':
                    json.Append("\\t");
                    break;
                default:
                    if (character < ' ')
                    {
                        json.Append("\\u");
                        json.Append(((int)character).ToString("X4"));
                    }
                    else
                    {
                        json.Append(character);
                    }

                    break;
            }
        }

        json.Append('"');
        writer.WriteRawValue(json.ToString());
    }
}
