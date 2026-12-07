namespace SopRecorder.Core.Session;

/// <summary>
/// Passwords are never captured. After the name fallbacks have resolved,
/// a password element's own name is removed before anything is written.
/// </summary>
public static class PasswordNames
{
    /// <summary>
    /// When <see cref="ElementInfo.IsPassword"/> is true, <see cref="ElementInfo.Name"/>
    /// becomes null. That same string is removed from <see cref="ElementInfo.ParentChain"/>
    /// so the password element's own name is not kept as a label. Other ancestor names stay.
    /// An element that is not a password field is unchanged, including Edit controls.
    /// </summary>
    public static SessionEvent Clear(SessionEvent sessionEvent)
    {
        ArgumentNullException.ThrowIfNull(sessionEvent);
        if (sessionEvent.Element is not { IsPassword: true } element)
            return sessionEvent;

        var cleared = ClearElement(element);
        return ReferenceEquals(cleared, element) ? sessionEvent : sessionEvent with { Element = cleared };
    }

    private static ElementInfo ClearElement(ElementInfo element)
    {
        var chain = WithoutOwnName(element.ParentChain, element.Name);
        if (element.Name is null && ReferenceEquals(chain, element.ParentChain))
            return element;

        return element with
        {
            Name = null,
            ParentChain = chain,
        };
    }

    private static IReadOnlyList<string> WithoutOwnName(IReadOnlyList<string> chain, string? ownName)
    {
        if (string.IsNullOrEmpty(ownName) || chain.Count == 0)
            return chain;

        var removed = false;
        var kept = new List<string>(chain.Count);
        foreach (var entry in chain)
        {
            if (string.Equals(entry, ownName, StringComparison.Ordinal))
            {
                removed = true;
                continue;
            }

            kept.Add(entry);
        }

        return removed ? kept : chain;
    }
}
