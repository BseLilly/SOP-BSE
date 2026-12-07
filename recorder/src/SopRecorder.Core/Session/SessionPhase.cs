namespace SopRecorder.Core.Session;

/// <summary>
/// Whether a recording session is running. Pause does not end the session.
/// </summary>
public enum SessionPhase
{
    Idle,
    Recording,
    Paused,
}
