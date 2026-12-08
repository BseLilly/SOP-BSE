using System.Text.Json;

namespace SopRecorder.Core.Session;

/// <summary>
/// Serializes <see cref="Session"/> and <see cref="SessionEvent"/> with the source generator.
/// A non-null <see cref="SessionEvent.Text"/> is refused here, on every event type.
/// <see cref="ComboKeys"/> refuses a shortcut on the wrong event, and a key combo without one.
/// </summary>
public static class SessionJson
{
    public static string Serialize(Session session)
    {
        ArgumentNullException.ThrowIfNull(session);
        TypedText.RejectIfPresent(session);
        ComboKeys.RejectIfInvalid(session);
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
        ComboKeys.RejectIfInvalid(sessionEvent);
        return JsonSerializer.Serialize(sessionEvent, SessionJsonContext.Default.SessionEvent);
    }

    public static SessionEvent DeserializeEvent(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return JsonSerializer.Deserialize(json, SessionJsonContext.Default.SessionEvent)
            ?? throw new JsonException("Event JSON was null.");
    }
}
