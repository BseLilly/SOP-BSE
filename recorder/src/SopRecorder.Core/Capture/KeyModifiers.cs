namespace SopRecorder.Core.Capture;

/// <summary>
/// Modifier state copied at one key-down. Shift alone is not a command modifier.
/// </summary>
public readonly record struct KeyModifiers(bool Ctrl, bool Alt, bool Shift, bool Win)
{
    public bool HasCommandModifier => Ctrl || Alt || Win;
}
