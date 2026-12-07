using System.Text.Json;

namespace SopRecorder.Core.Session;

/// <summary>
/// Serializes <see cref="Session"/> and <see cref="SessionEvent"/> with the source generator.
/// A non-null <see cref="SessionEvent.Text"/> is refused here so callers cannot persist it
/// by going around <see cref="SessionWriter"/>.
/// </summary>
public static class SessionJson
{
    public static string Serialize(Session session)
    {
        ArgumentNullException.ThrowIfNull(session);
        TypedText.RejectIfPresent(session);
        return JsonSerializer.Serialize(session, SessionJsonContext.Default.Session);
    }

    public static Session Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return JsonSerializer.Deserialize(json, SessionJsonContext.Default.Session)
            ?? throw new JsonException("Session JSON was null.");
    }

    public static string SerializeEvent(SessionEvent sessionEvent)
    {
        ArgumentNullException.ThrowIfNull(sessionEvent);
        TypedText.RejectIfPresent(sessionEvent);
        return JsonSerializer.Serialize(sessionEvent, SessionJsonContext.Default.SessionEvent);
    }

    public static SessionEvent DeserializeEvent(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return JsonSerializer.Deserialize(json, SessionJsonContext.Default.SessionEvent)
            ?? throw new JsonException("Event JSON was null.");
    }
}
