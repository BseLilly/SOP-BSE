namespace SopRecorder.Core.Capture;

/// <summary>
/// Formats a combo the way the recorder would show it, for example <c>Ctrl+S</c>.
/// Modifier order matches hotkey text: Ctrl, Shift, Alt, Win, then the key.
/// This is not called from the hook callback, and the result is not written to a session:
/// SPEC §6 has no field for it, and <c>text</c> cannot hold it.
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
        if (modifiers.Shift)
            parts.Add("Shift");
        if (modifiers.Alt)
            parts.Add("Alt");
        if (modifiers.Win)
            parts.Add("Win");
        parts.Add(token);
        combo = string.Join("+", parts);
        return true;
    }
}
