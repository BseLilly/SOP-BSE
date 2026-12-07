namespace SopRecorder.Core.Capture;

public enum RawInputKind : byte
{
    Mouse = 1,
    Typing = 2,
    Combo = 3,
    Flush = 4,
    Poll = 5,
}

/// <summary>
/// One item on the hook channel. Mouse copies coordinates. Typing and combo items
/// do not carry a virtual key, a scan code, or characters. Enter and Tab set
/// <see cref="FlushesTyping"/> so the open field can close without naming the key.
/// </summary>
public readonly record struct RawInput(
    RawInputKind Kind,
    int X,
    int Y,
    int Message,
    DateTimeOffset TimeUtc,
    long ForegroundHwnd,
    bool FlushesTyping)
{
    public static RawInput MouseDown(int x, int y, int message, DateTimeOffset timeUtc, long foregroundHwnd) =>
        new(RawInputKind.Mouse, x, y, message, timeUtc, foregroundHwnd, false);

    public static RawInput TypingKey(DateTimeOffset timeUtc, long foregroundHwnd) =>
        new(RawInputKind.Typing, 0, 0, 0, timeUtc, foregroundHwnd, false);

    public static RawInput ComboKey(DateTimeOffset timeUtc, long foregroundHwnd, bool flushesTyping) =>
        new(RawInputKind.Combo, 0, 0, 0, timeUtc, foregroundHwnd, flushesTyping);

    public static RawInput SessionFlush(DateTimeOffset timeUtc) =>
        new(RawInputKind.Flush, 0, 0, 0, timeUtc, 0, false);

    public static RawInput ForegroundPoll(DateTimeOffset timeUtc) =>
        new(RawInputKind.Poll, 0, 0, 0, timeUtc, 0, false);

    public RawMouseInput AsMouse() => new(X, Y, Message, TimeUtc, ForegroundHwnd);
}
