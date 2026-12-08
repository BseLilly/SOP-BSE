using SopRecorder.Core.Config;

namespace SopRecorder.Core.Capture;

/// <summary>
/// Decides whether a key-down is ignored, an opaque typing pulse, or a combo.
/// Does not allocate and does not build the combo string. The hook callback uses this
/// so a plain character's virtual key never enters the channel.
/// </summary>
public static class KeyInputClassifier
{
    public static KeyDecision Classify(
        int virtualKey,
        KeyModifiers modifiers,
        bool isRepeat,
        bool isInjected,
        bool isKeyUp,
        HotkeyChord recordHotkey,
        HotkeyChord pauseHotkey)
    {
        ArgumentNullException.ThrowIfNull(recordHotkey);
        ArgumentNullException.ThrowIfNull(pauseHotkey);

        if (isKeyUp || isInjected || VirtualKeys.IsModifier(virtualKey))
            return KeyDecision.Ignore;

        if (IsOwnHotkey(virtualKey, modifiers, recordHotkey) || IsOwnHotkey(virtualKey, modifiers, pauseHotkey))
            return KeyDecision.Ignore;

        // AltGr is Ctrl+Alt on a printable key (Shift may be down too). It types a character,
        // so it stays an opaque typing pulse. Ctrl+Alt+F4 is not printable and stays a combo.
        // A US layout's Ctrl+Alt+letter is treated the same way, so it is not a key combo.
        if (VirtualKeys.IsAltGrPrintable(virtualKey, modifiers))
            return KeyDecision.TypingKey;

        var combo = VirtualKeys.IsBareCombo(virtualKey) || modifiers.HasCommandModifier;
        if (!combo)
            return KeyDecision.TypingKey;

        if (isRepeat)
            return KeyDecision.Ignore;

        var flushes = virtualKey is VirtualKeys.Enter or VirtualKeys.Tab;
        return new KeyDecision(KeyKind.Combo, flushes);
    }

    private static bool IsOwnHotkey(int virtualKey, KeyModifiers modifiers, HotkeyChord chord) =>
        chord.Ctrl == modifiers.Ctrl
        && chord.Alt == modifiers.Alt
        && chord.Shift == modifiers.Shift
        && chord.Win == modifiers.Win
        && VirtualKeys.MatchesToken(virtualKey, chord.Key);
}
