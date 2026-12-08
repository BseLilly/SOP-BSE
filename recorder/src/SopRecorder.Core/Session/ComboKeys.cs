using System.Globalization;

namespace SopRecorder.Core.Session;

/// <summary>
/// <c>events[].keys</c> (SPEC §6). Only a <see cref="EventType.KeyCombo"/> may carry it,
/// and the value has to be one shortcut: modifiers Ctrl, Alt, Shift, Win in that order,
/// then one named key. A letter or digit needs Ctrl, Alt, or Win. Shift plus a letter
/// or digit is not a shortcut. <see cref="SessionEvent.Text"/> stays null.
/// </summary>
public static class ComboKeys
{
    public const string RejectionMessage = "A key combo must have a valid keys value, and no other event may.";

    public static void RejectIfInvalid(Session session)
    {
        ArgumentNullException.ThrowIfNull(session);
        foreach (var sessionEvent in session.Events)
            RejectIfInvalid(sessionEvent);
    }

    public static void RejectIfInvalid(SessionEvent sessionEvent)
    {
        ArgumentNullException.ThrowIfNull(sessionEvent);
        if (sessionEvent.Type == EventType.KeyCombo)
        {
            if (!IsValid(sessionEvent.Keys))
                throw new InvalidOperationException(RejectionMessage);
            return;
        }

        if (sessionEvent.Keys is not null)
            throw new InvalidOperationException(RejectionMessage);
    }

    public static bool IsValid(string? keys)
    {
        if (string.IsNullOrEmpty(keys))
            return false;

        var parts = keys.Split('+');
        if (parts.Length is < 1 or > 5)
            return false;

        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length == 0)
                return false;
        }

        if (!ModifiersInOrder(parts.AsSpan(0, parts.Length - 1), out var command))
            return false;

        var key = parts[^1];
        if (IsFunction(key) || key is "Enter" or "Esc" or "Tab")
            return true;

        if (IsLetterOrDigit(key))
            return command;

        return false;
    }

    private static bool ModifiersInOrder(ReadOnlySpan<string> modifiers, out bool command)
    {
        command = false;
        var stage = 0;
        foreach (var modifier in modifiers)
        {
            var next = modifier switch
            {
                "Ctrl" => 1,
                "Alt" => 2,
                "Shift" => 3,
                "Win" => 4,
                _ => 0,
            };
            if (next == 0 || next <= stage)
                return false;

            if (next is 1 or 2 or 4)
                command = true;
            stage = next;
        }

        return true;
    }

    private static bool IsLetterOrDigit(string key) =>
        key.Length == 1 && key[0] is >= 'A' and <= 'Z' or >= '0' and <= '9';

    private static bool IsFunction(string key)
    {
        if (key.Length is < 2 or > 3 || key[0] != 'F')
            return false;
        if (!int.TryParse(key.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            return false;
        return n is >= 1 and <= 24 && key == "F" + n.ToString(CultureInfo.InvariantCulture);
    }
}
