namespace SopRecorder.Core.Capture;

public interface IElementLookup
{
    ElementLookupResult Lookup(int x, int y, TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>
    /// Same lookup. <paramref name="processName"/> lets a guarded process refuse a second call
    /// while one is still inside that process. The default ignores the name.
    /// </summary>
    ElementLookupResult Lookup(
        int x,
        int y,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        string? processName) =>
        Lookup(x, y, timeout, cancellationToken);
}
