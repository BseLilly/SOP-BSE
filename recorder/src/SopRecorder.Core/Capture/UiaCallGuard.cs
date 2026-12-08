namespace SopRecorder.Core.Capture;

/// <summary>
/// Decides whether a click or focus lookup may call UI Automation.
/// Unsafe Revit surfaces are refused with no call. A guarded process that timed out
/// cools down that hwnd so the next event does not call again. A lookup that finishes
/// with no element does not. Other processes are always allowed.
/// </summary>
public sealed class UiaCallGuard
{
    /// <summary>
    /// Longer than the ~2s gap between the Home click and the access violation in the Revit dumps,
    /// so a retry does not land while an abandoned call may still be inside the provider.
    /// </summary>
    public static readonly TimeSpan Cooldown = TimeSpan.FromSeconds(5);

    private readonly object _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _until = new(StringComparer.Ordinal);

    public static bool ShouldQuery(
        UiaCallGuard? guard,
        IUiaFlight? flight,
        string? processName,
        IReadOnlyList<string>? windowClasses,
        long surfaceHwnd,
        DateTimeOffset now)
    {
        if (UiaSurfacePolicy.IsUnsafe(processName, windowClasses))
            return false;

        if (!UiaSurfacePolicy.IsGuarded(processName))
            return true;

        if (flight is not null && flight.Blocks(processName))
            return false;

        if (guard is not null && guard.IsCoolingDown(processName, surfaceHwnd, now))
            return false;

        return true;
    }

    public bool IsCoolingDown(string? processName, long surfaceHwnd, DateTimeOffset now)
    {
        if (!UiaSurfacePolicy.IsGuarded(processName) || surfaceHwnd == 0)
            return false;

        var key = Key(processName, surfaceHwnd);
        lock (_gate)
        {
            if (!_until.TryGetValue(key, out var until))
                return false;
            if (now < until)
                return true;
            _until.Remove(key);
            return false;
        }
    }

    /// <summary>
    /// Records a lookup that actually ran. Only a timeout starts the cooldown for that hwnd.
    /// A finished lookup with no element does not, and neither does a found element.
    /// Skipped lookups must not call this.
    /// </summary>
    public void Note(string? processName, long surfaceHwnd, ElementLookupResult result, DateTimeOffset now)
    {
        if (!UiaSurfacePolicy.IsGuarded(processName) || surfaceHwnd == 0)
            return;
        if (!result.TimedOut)
            return;

        var key = Key(processName, surfaceHwnd);
        lock (_gate)
        {
            _until[key] = now + Cooldown;
            if (_until.Count >= 32)
                DropExpired(now);
        }
    }

    private void DropExpired(DateTimeOffset now)
    {
        List<string>? stale = null;
        foreach (var pair in _until)
        {
            if (now >= pair.Value)
                (stale ??= new List<string>()).Add(pair.Key);
        }

        if (stale is null)
            return;
        foreach (var key in stale)
            _until.Remove(key);
    }

    private static string Key(string? processName, long surfaceHwnd) =>
        string.Concat(
            ProcessNames.ForEvent(processName).ToUpperInvariant(),
            "|",
            surfaceHwnd.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
