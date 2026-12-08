using System.Text.Json;

namespace SopRecorder.Core.Session;

/// <summary>
/// <c>events.ndjson</c>: one session header line, then one event per line.
/// A truncated final line (crash mid-append) is dropped. Earlier corrupt lines are not.
/// </summary>
internal static class SessionLog
{
    public static Session Rebuild(string ndjson, DateTimeOffset? endedAt)
    {
        ArgumentNullException.ThrowIfNull(ndjson);
        var lines = ContentLines(ndjson);
        if (lines.Count == 0)
            throw new InvalidDataException("events.ndjson has no complete records to recover.");

        var header = ReadHeader(lines[0], onlyLine: lines.Count == 1);
        var events = new List<SessionEvent>();
        for (var i = 1; i < lines.Count; i++)
        {
            if (TryReadEvent(lines[i], out var sessionEvent))
            {
                var cleaned = PasswordNames.Clear(TypedText.Cleared(sessionEvent));
                ComboKeys.RejectIfInvalid(cleaned);
                events.Add(cleaned);
                continue;
            }

            if (i == lines.Count - 1)
                break;

            throw new InvalidDataException($"events.ndjson line {i + 1} is corrupt.");
        }

        return header with
        {
            EndedAt = endedAt,
            Events = events,
        };
    }

    private static Session ReadHeader(string line, bool onlyLine)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(line);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(
                onlyLine
                    ? "events.ndjson header is truncated; nothing to recover."
                    : "events.ndjson header is corrupt.",
                ex);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out _))
                throw new InvalidDataException("events.ndjson must start with a session header.");

            Session? parsed;
            try
            {
                parsed = JsonSerializer.Deserialize(line, SessionJsonContext.Default.Session);
            }
            catch (JsonException ex)
            {
                throw new InvalidDataException("events.ndjson header could not be read.", ex);
            }

            if (parsed is null
                || string.IsNullOrWhiteSpace(parsed.SessionId)
                || string.IsNullOrWhiteSpace(parsed.RecorderVersion)
                || parsed.Machine is null
                || parsed.Machine.Os is null
                || parsed.Machine.Monitors is null
                || !root.TryGetProperty("startedAt", out _)
                || !root.TryGetProperty("sessionId", out _)
                || !root.TryGetProperty("machine", out _))
                throw new InvalidDataException("events.ndjson header is missing session fields.");

            if (parsed.SchemaVersion != Session.CurrentSchemaVersion)
                throw new InvalidDataException($"Unsupported schemaVersion {parsed.SchemaVersion}.");

            return parsed;
        }
    }

    private static bool TryReadEvent(string line, out SessionEvent sessionEvent)
    {
        sessionEvent = null!;
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return false;
            if (!root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String)
                return false;
            if (!root.TryGetProperty("index", out var index) || index.ValueKind != JsonValueKind.Number)
                return false;
            if (!root.TryGetProperty("t", out var timestamp) || timestamp.ValueKind != JsonValueKind.String)
                return false;

            var parsed = JsonSerializer.Deserialize(line, SessionJsonContext.Default.SessionEvent);
            if (parsed is null)
                return false;

            sessionEvent = parsed;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    internal static List<string> ContentLines(string text)
    {
        var lines = new List<string>();
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '\n')
                continue;

            AddIfContent(lines, text.Substring(start, i - start));
            start = i + 1;
        }

        if (start <= text.Length)
            AddIfContent(lines, text.Substring(start));

        return lines;
    }

    private static void AddIfContent(List<string> lines, string line)
    {
        if (line.EndsWith('\r'))
            line = line[..^1];
        if (line.Trim().Length == 0)
            return;
        lines.Add(line);
    }
}
