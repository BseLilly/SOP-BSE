namespace SopRecorder.Core.Session;

/// <summary>
/// End time written when <c>session.json</c> is rebuilt from <c>events.ndjson</c> after a crash.
/// </summary>
/// <remarks>
/// SPEC §6 shows <c>endedAt</c> on a recording that stopped, and does not say what a crash
/// recovery should store. Suggested answer: null. Stop never ran, so there is no end time.
/// Using the last event's <c>t</c>, or the time recovery happens to run, would invent one.
/// </remarks>
public static class CrashRecoveryEndedAt
{
    public static DateTimeOffset? Value => null;
}
