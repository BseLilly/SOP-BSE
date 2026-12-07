using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace SopRecorder.Core.Config;

/// <summary>
/// A global hotkey: at least one modifier and one key. Modifier order in the source
/// text does not matter. <see cref="ToString"/> uses Ctrl, Shift, Alt, Win, then the key.
/// </summary>
public sealed record HotkeyChord(bool Ctrl, bool Shift, bool Alt, bool Win, string Key)
{
    public const string RecordDefaultText = "Ctrl+Shift+R";

    public const string PauseDefaultText = "Ctrl+Shift+P";

    public static HotkeyChord RecordDefault { get; } = Parse(RecordDefaultText);

    public static HotkeyChord PauseDefault { get; } = Parse(PauseDefaultText);

    public static HotkeyChord Parse(string text)
    {
        if (!TryParse(text, out var chord))
            throw new FormatException($"Hotkey '{text}' is not valid.");
        return chord;
    }

    public static bool TryParse(string? text, [NotNullWhen(true)] out HotkeyChord? chord)
    {
        chord = null;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var ctrl = false;
        var shift = false;
        var alt = false;
        var win = false;
        string? key = null;

        foreach (var part in parts)
        {
            if (IsModifier(part, out var kind))
            {
                switch (kind)
                {
                    case Modifier.Ctrl:
                        ctrl = true;
                        break;
                    case Modifier.Shift:
                        shift = true;
                        break;
                    case Modifier.Alt:
                        alt = true;
                        break;
                    case Modifier.Win:
                        win = true;
                        break;
                }

                continue;
            }

            if (key is not null || !TryNormalizeKey(part, out var normalized))
                return false;
            key = normalized;
        }

        if (key is null || !(ctrl || shift || alt || win))
            return false;

        chord = new HotkeyChord(ctrl, shift, alt, win, key);
        return true;
    }

    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Ctrl)
            parts.Add("Ctrl");
        if (Shift)
            parts.Add("Shift");
        if (Alt)
            parts.Add("Alt");
        if (Win)
            parts.Add("Win");
        parts.Add(Key);
        return string.Join("+", parts);
    }

    private static bool IsModifier(string part, out Modifier kind)
    {
        if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)
            || part.Equals("Control", StringComparison.OrdinalIgnoreCase))
        {
            kind = Modifier.Ctrl;
            return true;
        }

        if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
        {
            kind = Modifier.Shift;
            return true;
        }

        if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase))
        {
            kind = Modifier.Alt;
            return true;
        }

        if (part.Equals("Win", StringComparison.OrdinalIgnoreCase)
            || part.Equals("Windows", StringComparison.OrdinalIgnoreCase))
        {
            kind = Modifier.Win;
            return true;
        }

        kind = default;
        return false;
    }

    private static bool TryNormalizeKey(string part, out string key)
    {
        key = "";
        if (part.Length == 1)
        {
            var c = char.ToUpperInvariant(part[0]);
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                key = c.ToString();
                return true;
            }

            return false;
        }

        if (part.Length is >= 2 and <= 3
            && (part[0] == 'F' || part[0] == 'f')
            && int.TryParse(part.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            && n is >= 1 and <= 24)
        {
            key = "F" + n.ToString(CultureInfo.InvariantCulture);
            return true;
        }

        return false;
    }

    private enum Modifier
    {
        Ctrl,
        Shift,
        Alt,
        Win,
    }
}
