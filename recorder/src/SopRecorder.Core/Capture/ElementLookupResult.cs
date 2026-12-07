namespace SopRecorder.Core.Capture;

/// <summary>
/// Result of a timed UIA lookup. Timeout and a missing element both carry no snapshot.
/// </summary>
public readonly record struct ElementLookupResult(ElementSnapshot? Element, bool TimedOut)
{
    public static ElementLookupResult Missing { get; } = new(null, false);

    public static ElementLookupResult Timeout { get; } = new(null, true);
}
