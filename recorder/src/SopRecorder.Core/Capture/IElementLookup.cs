namespace SopRecorder.Core.Capture;

public interface IElementLookup
{
    ElementLookupResult Lookup(int x, int y, TimeSpan timeout, CancellationToken cancellationToken);
}
