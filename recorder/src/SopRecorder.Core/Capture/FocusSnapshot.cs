using System.Globalization;
using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// The focused field at a typing pulse. <see cref="FieldKey"/> is a UIA runtime id when the
/// lookup has one. It is not stored in the session. The accessible name is not part of the
/// key: on some edits that name is the current text.
/// </summary>
public sealed record FocusSnapshot(
    string? FieldKey,
    ElementInfo? Element,
    LabelSource LabelSource,
    WindowInfo Window)
{
    public bool SameField(FocusSnapshot other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (FieldKey is not null && other.FieldKey is not null)
            return string.Equals(FieldKey, other.FieldKey, StringComparison.Ordinal);
        return StructuralKey(this) == StructuralKey(other);
    }

    public static string StructuralKey(FocusSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var element = snapshot.Element;
        if (element is null)
            return "none";

        return string.Join(
            '\u001f',
            element.ControlType,
            element.AutomationId,
            element.ClassName,
            element.Bounds.X.ToString(CultureInfo.InvariantCulture),
            element.Bounds.Y.ToString(CultureInfo.InvariantCulture),
            element.Bounds.Width.ToString(CultureInfo.InvariantCulture),
            element.Bounds.Height.ToString(CultureInfo.InvariantCulture),
            element.IsPassword ? "1" : "0");
    }
}
