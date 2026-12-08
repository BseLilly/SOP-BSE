namespace SopRecorder.Core.Capture;

/// <summary>
/// Formats a combo for <c>events[].keys</c>, for example <c>Ctrl+S</c>.
/// Modifier order is Ctrl, Alt, Shift, Win, then the key.
/// The hook callback uses this only after a key has already been classified as a combo.
/// </summary>
public static class KeyComboFormat
{
    public static bool TryFormat(int virtualKey, KeyModifiers modifiers, out string combo)
    {
        if (!VirtualKeys.TryToken(virtualKey, out var token))
        {
            combo = string.Empty;
            return false;
        }

        var parts = new List<string>(5);
        if (modifiers.Ctrl)
            parts.Add("Ctrl");
        if (modifiers.Alt)
            parts.Add("Alt");
        if (modifiers.Shift)
            parts.Add("Shift");
        if (modifiers.Win)
            parts.Add("Win");
        parts.Add(token);
        combo = string.Join("+", parts);
        return true;
    }
}
