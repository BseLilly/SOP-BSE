using System.Globalization;

namespace SopRecorder.Core.Capture;

/// <summary>
/// Virtual-key codes used to classify a key. Plain characters are not turned into text here.
/// </summary>
public static class VirtualKeys
{
    public const int Backspace = 0x08;
    public const int Tab = 0x09;
    public const int Enter = 0x0D;
    public const int Escape = 0x1B;
    public const int Space = 0x20;
    public const int PageUp = 0x21;
    public const int PageDown = 0x22;
    public const int End = 0x23;
    public const int Home = 0x24;
    public const int Left = 0x25;
    public const int Up = 0x26;
    public const int Right = 0x27;
    public const int Down = 0x28;
    public const int PrintScreen = 0x2C;
    public const int Insert = 0x2D;
    public const int Delete = 0x2E;
    public const int Digit0 = 0x30;
    public const int A = 0x41;
    public const int P = 0x50;
    public const int R = 0x52;
    public const int S = 0x53;
    public const int Apps = 0x5D;
    public const int Numpad0 = 0x60;
    public const int Multiply = 0x6A;
    public const int Add = 0x6B;
    public const int Subtract = 0x6D;
    public const int Decimal = 0x6E;
    public const int Divide = 0x6F;
    public const int F1 = 0x70;
    public const int F24 = 0x87;

    public static bool IsModifier(int virtualKey) => virtualKey is
        0x10 or 0x11 or 0x12 or 0x5B or 0x5C or 0xA0 or 0xA1 or 0xA2 or 0xA3 or 0xA4 or 0xA5;

    public static bool IsFunction(int virtualKey) => virtualKey is >= F1 and <= F24;

    public static bool IsBareCombo(int virtualKey) =>
        IsFunction(virtualKey) || virtualKey is Enter or Escape or Tab;

    /// <summary>
    /// Letters, digits, space, numpad digits, and OEM punctuation.
    /// AltGr (Ctrl+Alt) on these must not become a key combo.
    /// </summary>
    public static bool IsPrintable(int virtualKey)
    {
        if (virtualKey is >= A and <= 0x5A)
            return true;
        if (virtualKey is >= Digit0 and <= 0x39)
            return true;
        if (virtualKey is >= Numpad0 and <= 0x69)
            return true;
        if (virtualKey == Space)
            return true;
        if (virtualKey is >= 0xBA and <= 0xC0)
            return true;
        if (virtualKey is >= 0xDB and <= 0xDF)
            return true;
        return virtualKey == 0xE2;
    }

    public static bool IsAltGrPrintable(int virtualKey, KeyModifiers modifiers) =>
        modifiers.Ctrl && modifiers.Alt && !modifiers.Win && IsPrintable(virtualKey);

    /// <summary>
    /// Compares a virtual key to a hotkey token (<c>A</c>–<c>Z</c>, <c>0</c>–<c>9</c>, <c>F1</c>–<c>F24</c>)
    /// without allocating.
    /// </summary>
    public static bool MatchesToken(int virtualKey, string? token)
    {
        if (string.IsNullOrEmpty(token))
            return false;

        if (token.Length == 1)
        {
            var c = token[0];
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
                return virtualKey == c;
            return false;
        }

        if (token.Length is >= 2 and <= 3
            && token[0] == 'F'
            && int.TryParse(token.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            && n is >= 1 and <= 24)
        {
            return virtualKey == F1 + n - 1;
        }

        return false;
    }

    public static bool TryToken(int virtualKey, out string token)
    {
        if (virtualKey is >= A and <= 0x5A or >= Digit0 and <= 0x39)
        {
            token = ((char)virtualKey).ToString();
            return true;
        }

        if (IsFunction(virtualKey))
        {
            token = "F" + (virtualKey - F1 + 1).ToString(CultureInfo.InvariantCulture);
            return true;
        }

        if (virtualKey is >= Numpad0 and <= 0x69)
        {
            token = "Num" + (virtualKey - Numpad0).ToString(CultureInfo.InvariantCulture);
            return true;
        }

        token = virtualKey switch
        {
            Enter => "Enter",
            Escape => "Esc",
            Tab => "Tab",
            Space => "Space",
            Backspace => "Backspace",
            Delete => "Delete",
            Insert => "Insert",
            Left => "Left",
            Right => "Right",
            Up => "Up",
            Down => "Down",
            Home => "Home",
            End => "End",
            PageUp => "PageUp",
            PageDown => "PageDown",
            PrintScreen => "PrintScreen",
            Apps => "Apps",
            Multiply => "NumMultiply",
            Add => "NumAdd",
            Subtract => "NumSubtract",
            Decimal => "NumDecimal",
            Divide => "NumDivide",
            0xBA => "Oem1",
            0xBB => "OemPlus",
            0xBC => "OemComma",
            0xBD => "OemMinus",
            0xBE => "OemPeriod",
            0xBF => "Oem2",
            0xC0 => "Oem3",
            0xDB => "Oem4",
            0xDC => "Oem5",
            0xDD => "Oem6",
            0xDE => "Oem7",
            0xDF => "Oem8",
            0xE2 => "Oem102",
            _ => "",
        };
        return token.Length > 0;
    }
}
