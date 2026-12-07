namespace SopRecorder.Tests;

internal static class SpecSessionExample
{
    public static string Read()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "SPEC.md");
        var spec = File.ReadAllText(path);
        var searchFrom = 0;
        while (true)
        {
            var start = spec.IndexOf("```json", searchFrom, StringComparison.Ordinal);
            if (start < 0)
                throw new InvalidOperationException("SPEC.md has no ```json example containing schemaVersion.");

            start += "```json".Length;
            var end = spec.IndexOf("```", start, StringComparison.Ordinal);
            if (end < 0)
                throw new InvalidOperationException("SPEC.md JSON fence is not closed.");

            var body = spec[start..end].Trim();
            if (body.Contains("\"schemaVersion\"", StringComparison.Ordinal))
                return body;

            searchFrom = end + 3;
        }
    }
}
