using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// Maps a low-level mouse message to a session event.
/// The hook callback uses <see cref="IsButtonDown"/> only, so it can return without UIA or I/O.
/// </summary>
public static class MouseMessageMap
{
    public const int LeftDown = 0x0201;
    public const int LeftDouble = 0x0203;
    public const int RightDown = 0x0204;
    public const int RightDouble = 0x0206;
    public const int MiddleDown = 0x0207;
    public const int MiddleDouble = 0x0209;
    public const int XButtonDown = 0x020B;
    public const int XButtonDouble = 0x020D;

    /// <summary>
    /// True for button-down messages, including ones the session does not store.
    /// Mouse move and wheel are false so the hook does not enqueue them.
    /// </summary>
    public static bool IsButtonDown(int message) => message switch
    {
        LeftDown or LeftDouble or RightDown or RightDouble
            or MiddleDown or MiddleDouble or XButtonDown or XButtonDouble => true,
        _ => false,
    };

    /// <summary>
    /// Left-down is <see cref="EventType.Click"/>. Right-down is <see cref="EventType.RightClick"/>.
    /// A left double-click message is <see cref="EventType.DoubleClick"/>.
    /// Middle and X buttons are not mapped: RECORDER.md does not define them.
    /// </summary>
    public static bool TryMap(int message, out EventType type, out string button)
    {
        switch (message)
        {
            case LeftDown:
                type = EventType.Click;
                button = "left";
                return true;
            case LeftDouble:
                type = EventType.DoubleClick;
                button = "left";
                return true;
            case RightDown:
            case RightDouble:
                type = EventType.RightClick;
                button = "right";
                return true;
            default:
                type = default;
                button = string.Empty;
                return false;
        }
    }
}
