namespace SopRecorder.Core.Capture;

/// <summary>
/// Counts UI Automation calls that have entered a guarded process and not yet returned,
/// including after the worker stopped waiting. One STA thread still runs a single call
/// at a time. This only refuses a second call into the same guarded process.
/// </summary>
public sealed class UiaFlightCounter : IUiaFlight
{
    private int _outstanding;

    public bool Blocks(string? processName) =>
        UiaSurfacePolicy.IsGuarded(processName) && Volatile.Read(ref _outstanding) > 0;

    public void Enter(string? processName)
    {
        if (UiaSurfacePolicy.IsGuarded(processName))
            Interlocked.Increment(ref _outstanding);
    }

    public void Leave(string? processName)
    {
        if (!UiaSurfacePolicy.IsGuarded(processName))
            return;

        int seen;
        do
        {
            seen = Volatile.Read(ref _outstanding);
            if (seen <= 0)
                return;
        }
        while (Interlocked.CompareExchange(ref _outstanding, seen - 1, seen) != seen);
    }
}
