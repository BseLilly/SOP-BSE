namespace SopRecorder.Core.Session;

/// <summary>
/// <c>events[].element</c> from UI Automation. <see cref="IsPassword"/> marks a
/// password field; this ticket still never stores what was typed into it.
/// </summary>
public sealed record ElementInfo(
    string? Name,
    string? ControlType,
    string? AutomationId,
    string? ClassName,
    Bounds Bounds,
    bool IsPassword,
    IReadOnlyList<string> ParentChain);
