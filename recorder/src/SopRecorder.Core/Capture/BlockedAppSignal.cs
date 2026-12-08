namespace SopRecorder.Core.Capture;

/// <summary>
/// Tells the badge when the foreground app is on the blocklist.
/// The same value is not reported twice. A throw in the callback is swallowed
/// so a badge failure cannot drop later events.
/// </summary>
public sealed class BlockedAppSignal
{
    private readonly Action<bool> _changed;
    private bool _blocked;

    public BlockedAppSignal(Action<bool> changed)
    {
        _changed = changed ?? throw new ArgumentNullException(nameof(changed));
    }

    public bool IsBlocked => _blocked;

    public void Set(bool blocked)
    {
        if (_blocked == blocked)
            return;
        _blocked = blocked;
        try
        {
            _changed(blocked);
        }
        catch (Exception)
        {
        }
    }
}
