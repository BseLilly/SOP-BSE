using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// Builds <see cref="ElementInfo"/> and <see cref="LabelSource"/> from a snapshot.
/// A null snapshot (timeout or the element was gone) is <see cref="LabelSource.None"/>.
/// An element with no usable name is kept, also with <see cref="LabelSource.None"/>.
/// </summary>
public static class ElementLabel
{
    public const int MaxAncestors = 4;

    public static (ElementInfo? Element, LabelSource Source) From(ElementSnapshot? snapshot)
    {
        if (snapshot is null)
            return (null, LabelSource.None);

        var name = ElementNameResolver.Resolve(snapshot.Names);
        var source = name is null ? LabelSource.None : LabelSource.Uia;
        var element = new ElementInfo(
            name,
            BlankToNull(snapshot.ControlType),
            BlankToNull(snapshot.AutomationId),
            BlankToNull(snapshot.ClassName),
            snapshot.Bounds,
            snapshot.IsPassword,
            ParentChain(snapshot));
        return (element, source);
    }

    public static bool NeedsParentName(string? controlType) =>
        controlType is "ListItem" or "TreeItem" or "MenuItem";

    private static IReadOnlyList<string> ParentChain(ElementSnapshot snapshot)
    {
        var chain = new List<string>(MaxAncestors);
        var ancestors = snapshot.Ancestors;
        var limit = Math.Min(MaxAncestors, ancestors.Count);
        for (var i = 0; i < limit; i++)
        {
            var ancestor = BlankToNull(ancestors[i]);
            if (ancestor is not null)
                chain.Add(ancestor);
        }

        if (NeedsParentName(snapshot.ControlType) && snapshot.ImmediateParentNames is { } parentNames)
        {
            var parent = ElementNameResolver.Resolve(parentNames);
            if (parent is not null && (chain.Count == 0 || !string.Equals(chain[0], parent, StringComparison.Ordinal)))
            {
                chain.Insert(0, parent);
                if (chain.Count > MaxAncestors)
                    chain.RemoveAt(chain.Count - 1);
            }
        }

        return chain.ToArray();
    }

    private static string? BlankToNull(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        return value.Trim();
    }
}
