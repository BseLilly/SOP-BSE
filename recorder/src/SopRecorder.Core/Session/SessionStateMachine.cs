namespace SopRecorder.Core.Session;

/// <summary>
/// Legal Idle / Recording / Paused transitions. Invalid commands throw and do not change phase.
/// </summary>
public static class SessionStateMachine
{
    public const string RecordingBadgeText = "● Recording";

    public const string PausedBadgeText = "Paused";

    public const string BlockedAppBadgeText = "Paused (blocked app)";

    /// <summary>
    /// Returns false for a command the phase does not allow. <paramref name="next"/> is
    /// <paramref name="phase"/> in that case.
    /// </summary>
    public static bool TryTransition(SessionPhase phase, SessionCommand command, out SessionPhase next)
    {
        switch (phase, command)
        {
            case (SessionPhase.Idle, SessionCommand.Record):
                next = SessionPhase.Recording;
                return true;
            case (SessionPhase.Recording, SessionCommand.Pause):
                next = SessionPhase.Paused;
                return true;
            case (SessionPhase.Recording, SessionCommand.Stop):
                next = SessionPhase.Idle;
                return true;
            case (SessionPhase.Paused, SessionCommand.Resume):
                next = SessionPhase.Recording;
                return true;
            case (SessionPhase.Paused, SessionCommand.Stop):
                next = SessionPhase.Idle;
                return true;
            default:
                next = phase;
                return false;
        }
    }

    public static SessionPhase Transition(SessionPhase phase, SessionCommand command)
    {
        if (!TryTransition(phase, command, out var next))
            throw new InvalidOperationException($"Cannot {command} from {phase}.");
        return next;
    }

    /// <summary>
    /// Ctrl+Shift+R. Idle starts a session. Recording or Paused stops it.
    /// </summary>
    public static SessionCommand? RecordStopToggle(SessionPhase phase) => phase switch
    {
        SessionPhase.Idle => SessionCommand.Record,
        SessionPhase.Recording or SessionPhase.Paused => SessionCommand.Stop,
        _ => throw Unknown(phase),
    };

    /// <summary>
    /// Ctrl+Shift+P. Idle does nothing, because there is no session to pause.
    /// </summary>
    public static SessionCommand? PauseResumeToggle(SessionPhase phase) => phase switch
    {
        SessionPhase.Idle => null,
        SessionPhase.Recording => SessionCommand.Pause,
        SessionPhase.Paused => SessionCommand.Resume,
        _ => throw Unknown(phase),
    };

    /// <summary>
    /// Null when the badge must be hidden (idle / stopped).
    /// </summary>
    public static string? BadgeText(SessionPhase phase) => BadgeText(phase, blockedApp: false);

    /// <summary>
    /// While recording, a blocklisted foreground app replaces the recording caption.
    /// Pause and idle keep their own captions.
    /// </summary>
    public static string? BadgeText(SessionPhase phase, bool blockedApp)
    {
        if (phase == SessionPhase.Recording && blockedApp)
            return BlockedAppBadgeText;
        return phase switch
        {
            SessionPhase.Idle => null,
            SessionPhase.Recording => RecordingBadgeText,
            SessionPhase.Paused => PausedBadgeText,
            _ => throw Unknown(phase),
        };
    }

    /// <summary>
    /// Red tray icon for the whole active session, including pause. Grey only when idle.
    /// </summary>
    public static bool UsesRecordingTrayIcon(SessionPhase phase) => phase switch
    {
        SessionPhase.Idle => false,
        SessionPhase.Recording or SessionPhase.Paused => true,
        _ => throw Unknown(phase),
    };

    public static SessionMenu Menu(SessionPhase phase) => phase switch
    {
        SessionPhase.Idle => new(RecordEnabled: true, PauseResumeEnabled: false, PauseResumeLabel: "Pause", StopEnabled: false),
        SessionPhase.Recording => new(RecordEnabled: false, PauseResumeEnabled: true, PauseResumeLabel: "Pause", StopEnabled: true),
        SessionPhase.Paused => new(RecordEnabled: false, PauseResumeEnabled: true, PauseResumeLabel: "Resume", StopEnabled: true),
        _ => throw Unknown(phase),
    };

    private static InvalidOperationException Unknown(SessionPhase phase) =>
        new($"Unknown session state {phase}.");
}
