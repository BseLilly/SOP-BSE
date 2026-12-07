namespace SopRecorder.Core.Capture;

/// <summary>
/// Name strings collected for one element. There is no value field:
/// the Value pattern and LegacyIAccessible value are never captured.
/// </summary>
public readonly record struct NameCandidates(
    string? Name,
    string? LegacyAccessibleName,
    string? HelpText,
    string? LabeledByName,
    string? FirstNamedChildName)
{
    public static NameCandidates Empty { get; } = new(null, null, null, null, null);
}
