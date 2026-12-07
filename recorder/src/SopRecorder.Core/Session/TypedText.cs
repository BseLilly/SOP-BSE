namespace SopRecorder.Core.Session;

/// <summary>
/// Keeps typed text out of every file this assembly writes.
/// The <see cref="SessionEvent.Text"/> property still exists so the schema can be modeled.
/// </summary>
public static class TypedText
{
    public const string RejectionMessage = "Typed text must not be persisted.";

    public static void RejectIfPresent(Session session)
    {
        ArgumentNullException.ThrowIfNull(session);
        foreach (var sessionEvent in session.Events)
            RejectIfPresent(sessionEvent);
    }

    public static void RejectIfPresent(SessionEvent sessionEvent)
    {
        ArgumentNullException.ThrowIfNull(sessionEvent);
        if (sessionEvent.Text is not null)
            throw new InvalidOperationException(RejectionMessage);
    }

    /// <summary>
    /// Drops <see cref="SessionEvent.Text"/> so a recovered document cannot keep it.
    /// Used when the log line was not written by <see cref="SessionWriter"/> (which rejects text).
    /// </summary>
    public static SessionEvent Cleared(SessionEvent sessionEvent)
    {
        ArgumentNullException.ThrowIfNull(sessionEvent);
        return sessionEvent.Text is null ? sessionEvent : sessionEvent with { Text = null };
    }
}
