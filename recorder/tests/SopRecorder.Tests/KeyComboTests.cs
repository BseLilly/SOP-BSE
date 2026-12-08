using SopRecorder.Core.Capture;
using SopRecorder.Core.Config;

namespace SopRecorder.Tests;

public class KeyComboTests
{
    private static readonly HotkeyChord Record = HotkeyChord.RecordDefault;
    private static readonly HotkeyChord Pause = HotkeyChord.PauseDefault;

    [Theory(DisplayName = "Key combos format as Ctrl+S")]
    [InlineData(VirtualKeys.S, true, false, false, false, "Ctrl+S")]
    [InlineData(VirtualKeys.S, true, false, true, false, "Ctrl+Shift+S")]
    [InlineData(VirtualKeys.S, false, false, false, true, "Win+S")]
    [InlineData(VirtualKeys.F1 + 4, false, false, false, false, "F5")]
    [InlineData(VirtualKeys.Enter, false, false, false, false, "Enter")]
    [InlineData(VirtualKeys.Escape, false, false, false, false, "Esc")]
    [InlineData(VirtualKeys.Tab, false, false, false, false, "Tab")]
    [InlineData(VirtualKeys.Enter, true, true, false, false, "Ctrl+Alt+Enter")]
    [InlineData(VirtualKeys.F1 + 3, true, true, false, false, "Ctrl+Alt+F4")]
    [InlineData(VirtualKeys.S, true, true, true, true, "Ctrl+Alt+Shift+Win+S")]
    public void Formats_modifier_order(int virtualKey, bool ctrl, bool alt, bool shift, bool win, string expected)
    {
        Assert.True(KeyComboFormat.TryFormat(virtualKey, new KeyModifiers(ctrl, alt, shift, win), out var combo));
        Assert.Equal(expected, combo);
    }

    [Fact(DisplayName = "Shift alone and Shift+letter are not combos")]
    public void Shift_is_not_a_combo()
    {
        var shift = new KeyModifiers(false, false, true, false);
        Assert.Equal(KeyKind.Typing, Classify(VirtualKeys.A, shift, keyUp: false).Kind);
        Assert.Equal(KeyKind.Typing, Classify(VirtualKeys.S, shift, keyUp: false).Kind);
        Assert.Equal(KeyKind.Ignore, Classify(0x10, shift, keyUp: false).Kind);
        Assert.Equal(KeyKind.Combo, Classify(VirtualKeys.F1, shift, keyUp: false).Kind);
        Assert.Equal("Shift+F1", Format(VirtualKeys.F1, shift));
    }

    [Fact(DisplayName = "AltGr printable keys stay typing")]
    public void AltGr_printable_is_typing()
    {
        var altGr = new KeyModifiers(true, true, false, false);
        var shifted = new KeyModifiers(true, true, true, false);
        Assert.Equal(KeyKind.Typing, Classify(VirtualKeys.S, altGr, keyUp: false).Kind);
        Assert.Equal(KeyKind.Typing, Classify(VirtualKeys.Digit0, shifted, keyUp: false).Kind);
        Assert.Equal(KeyKind.Combo, Classify(VirtualKeys.F1 + 3, altGr, keyUp: false).Kind);
        Assert.Equal(KeyKind.Combo, Classify(VirtualKeys.S, new KeyModifiers(true, true, false, true), keyUp: false).Kind);
    }

    [Fact(DisplayName = "Ctrl+Shift+R and Ctrl+Shift+P are ignored")]
    public void Own_hotkeys_are_ignored()
    {
        var chord = new KeyModifiers(true, false, true, false);
        Assert.Equal(KeyKind.Ignore, Classify(VirtualKeys.R, chord, keyUp: false).Kind);
        Assert.Equal(KeyKind.Ignore, Classify(VirtualKeys.P, chord, keyUp: false).Kind);
        Assert.Equal(KeyKind.Combo, Classify(VirtualKeys.S, chord, keyUp: false).Kind);
        Assert.Equal("Ctrl+Shift+S", Format(VirtualKeys.S, chord));
    }

    [Fact(DisplayName = "A remapped record hotkey is ignored")]
    public void Configured_hotkey_is_ignored()
    {
        var altF9 = HotkeyChord.Parse("Alt+F9");
        var decision = KeyInputClassifier.Classify(
            VirtualKeys.F1 + 8,
            new KeyModifiers(false, true, false, false),
            isRepeat: false,
            isInjected: false,
            isKeyUp: false,
            altF9,
            Pause);
        Assert.Equal(KeyKind.Ignore, decision.Kind);
        Assert.Equal(
            KeyKind.Combo,
            KeyInputClassifier.Classify(
                VirtualKeys.R,
                new KeyModifiers(true, false, true, false),
                false,
                false,
                false,
                altF9,
                Pause).Kind);
    }

    [Fact(DisplayName = "Key-up, injected keys, and combo repeats are ignored")]
    public void Key_up_injected_and_repeat_are_ignored()
    {
        var ctrl = new KeyModifiers(true, false, false, false);
        Assert.Equal(KeyKind.Ignore, Classify(VirtualKeys.S, ctrl, keyUp: true).Kind);
        Assert.Equal(KeyKind.Ignore, Classify(VirtualKeys.S, ctrl, keyUp: false, injected: true).Kind);
        Assert.Equal(KeyKind.Ignore, Classify(VirtualKeys.S, ctrl, keyUp: false, repeat: true).Kind);
        Assert.Equal(KeyKind.Typing, Classify(VirtualKeys.S, new KeyModifiers(false, false, false, false), keyUp: false, repeat: true).Kind);

        var enter = Classify(VirtualKeys.Enter, new KeyModifiers(false, false, false, false), keyUp: false);
        Assert.Equal(KeyKind.Combo, enter.Kind);
        Assert.True(enter.FlushesTyping);
        Assert.False(Classify(VirtualKeys.Escape, new KeyModifiers(false, false, false, false), keyUp: false).FlushesTyping);
        Assert.True(Classify(VirtualKeys.Tab, ctrl, keyUp: false).FlushesTyping);
    }

    private static KeyDecision Classify(
        int virtualKey,
        KeyModifiers modifiers,
        bool keyUp,
        bool repeat = false,
        bool injected = false) =>
        KeyInputClassifier.Classify(virtualKey, modifiers, repeat, injected, keyUp, Record, Pause);

    private static string Format(int virtualKey, KeyModifiers modifiers)
    {
        Assert.True(KeyComboFormat.TryFormat(virtualKey, modifiers, out var combo));
        return combo;
    }
}
