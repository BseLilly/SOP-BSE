namespace SopRecorder.Core.Session;

/// <summary>
/// End time stored when crash recovery rebuilds <c>session.json</c>.
/// </summary>
/// <remarks>
/// Decided: sessions rebuilt by crash recovery store <c>endedAt</c> = null.
/// No end time is invented. Stop never ran, so recovery does not use the last
/// event's <c>t</c> and does not use the clock time when recovery runs.
/// </remarks>
public static class CrashRecoveryEndedAt
{
    public static DateTimeOffset? Value => null;
}
