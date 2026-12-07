namespace SopRecorder.Core.Capture;

/// <summary>
/// RECORDER.md name order: Name, LegacyIAccessible.Name, HelpText, LabeledBy, first named child.
/// Blank strings are skipped. This does not read a control's text value; callers must not put one in.
/// </summary>
public static class ElementNameResolver
{
    public static string? Resolve(NameCandidates candidates)
    {
        return First(candidates.Name)
            ?? First(candidates.LegacyAccessibleName)
            ?? First(candidates.HelpText)
            ?? First(candidates.LabeledByName)
            ?? First(candidates.FirstNamedChildName);
    }

    private static string? First(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        return value.Trim();
    }
}
