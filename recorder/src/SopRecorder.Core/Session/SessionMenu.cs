namespace SopRecorder.Core.Session;

/// <summary>
/// Which tray commands apply to a <see cref="SessionPhase"/>.
/// Open-folder and Quit are always available and are not part of this.
/// </summary>
public readonly record struct SessionMenu(
    bool RecordEnabled,
    bool PauseResumeEnabled,
    string PauseResumeLabel,
    bool StopEnabled);
