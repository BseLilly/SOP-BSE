namespace SopRecorder.Core.Config;

/// <summary>
/// Process file names whose clicks and keys are dropped.
/// Matching ignores case and a trailing <c>.exe</c>, and does not use the directory.
/// </summary>
public sealed record ProcessBlocklist(string Canonical)
{
    public static ProcessBlocklist Default { get; } = FromNames(
    [
        "KeePass.exe",
        "1Password.exe",
        "Bitwarden.exe",
        "LastPass.exe",
    ]);

    public static ProcessBlocklist Empty { get; } = new(string.Empty);

    public static ProcessBlocklist FromNames(IEnumerable<string>? names)
    {
        var ordered = new SortedSet<string>(StringComparer.Ordinal);
        if (names is not null)
        {
            foreach (var name in names)
            {
                var key = Normalize(name);
                if (key.Length > 0)
                    ordered.Add(key);
            }
        }

        return ordered.Count == 0 ? Empty : new ProcessBlocklist(string.Join('|', ordered));
    }

    public bool Matches(string? processName)
    {
        var key = Normalize(processName);
        if (key.Length == 0 || Canonical.Length == 0)
            return false;

        var rest = Canonical.AsSpan();
        while (rest.Length > 0)
        {
            var cut = rest.IndexOf('|');
            var part = cut < 0 ? rest : rest[..cut];
            if (part.Equals(key, StringComparison.Ordinal))
                return true;
            if (cut < 0)
                break;
            rest = rest[(cut + 1)..];
        }

        return false;
    }

    /// <summary>
    /// File name only, without a trailing <c>.exe</c>, compared as invariant lowercase.
    /// </summary>
    public static string Normalize(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
            return string.Empty;

        var trimmed = processName.Trim().Trim('"');
        var slash = Math.Max(trimmed.LastIndexOf('\\'), trimmed.LastIndexOf('/'));
        var file = slash >= 0 ? trimmed[(slash + 1)..] : trimmed;
        if (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            file = file[..^4];
        return file.ToLowerInvariant();
    }
}
