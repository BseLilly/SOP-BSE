namespace SopRecorder.Core.Capture;

public interface IFocusLookup
{
    ElementLookupResult LookupFocused(TimeSpan timeout, CancellationToken cancellationToken);
}
