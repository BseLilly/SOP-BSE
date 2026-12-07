namespace SopRecorder.Core.Capture;

public enum KeyKind : byte
{
    Ignore = 0,
    Typing = 1,
    Combo = 2,
}

/// <summary>
/// What to do with one key-down. <see cref="KeyKind.Typing"/> carries no virtual key and no characters.
/// <see cref="KeyKind.Combo"/> is safe to describe, but this value does not include the combo string.
/// </summary>
public readonly record struct KeyDecision(KeyKind Kind, bool FlushesTyping)
{
    public static KeyDecision Ignore { get; } = new(KeyKind.Ignore, false);

    public static KeyDecision TypingKey { get; } = new(KeyKind.Typing, false);
}
