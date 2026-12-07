namespace SopRecorder.Core.Session;

/// <summary>
/// A user action that changes <see cref="SessionPhase"/>.
/// </summary>
public enum SessionCommand
{
    Record,
    Pause,
    Resume,
    Stop,
}
