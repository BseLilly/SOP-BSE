using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// UIA facts for one point, before name fallback and <see cref="LabelSource"/> are chosen.
/// <see cref="Ancestors"/> is nearest-first and already limited to the walk (up to 4).
/// A null entry is an ancestor with no name. <see cref="ImmediateParentNames"/> is set
/// for list, tree, and menu items so the parent name can use the same fallbacks.
/// </summary>
public sealed record ElementSnapshot(
    NameCandidates Names,
    string? ControlType,
    string? AutomationId,
    string? ClassName,
    Bounds Bounds,
    bool IsPassword,
    IReadOnlyList<string?> Ancestors,
    NameCandidates? ImmediateParentNames,
    string? FieldKey = null);
