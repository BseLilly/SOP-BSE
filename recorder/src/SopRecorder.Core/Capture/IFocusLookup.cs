namespace SopRecorder.Core.Capture;

public interface IFocusLookup
{
    ElementLookupResult LookupFocused(TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>
    /// Same lookup. <paramref name="processName"/> lets a guarded process refuse a second call
    /// while one is still inside that process. The default ignores the name.
    /// </summary>
    ElementLookupResult LookupFocused(
        TimeSpan timeout,
        CancellationToken cancellationToken,
        string? processName) =>
        LookupFocused(timeout, cancellationToken);
}
