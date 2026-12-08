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
/// One item on the hook channel. Mouse copies coordinates. A typing item carries no virtual key
/// and no shortcut. A combo item carries the formatted <c>keys</c> string (for example <c>Ctrl+S</c>),
/// not the virtual key or scan code. Enter and Tab set <see cref="FlushesTyping"/>.
/// </summary>
public readonly record struct RawInput(
    RawInputKind Kind,
    int X,
    int Y,
    int Message,
    DateTimeOffset TimeUtc,
    long ForegroundHwnd,
    bool FlushesTyping,
    string? Keys = null)
{
    public static RawInput MouseDown(int x, int y, int message, DateTimeOffset timeUtc, long foregroundHwnd) =>
        new(RawInputKind.Mouse, x, y, message, timeUtc, foregroundHwnd, false);

    public static RawInput TypingKey(DateTimeOffset timeUtc, long foregroundHwnd) =>
        new(RawInputKind.Typing, 0, 0, 0, timeUtc, foregroundHwnd, false);

    public static RawInput ComboKey(DateTimeOffset timeUtc, long foregroundHwnd, bool flushesTyping, string keys) =>
        new(RawInputKind.Combo, 0, 0, 0, timeUtc, foregroundHwnd, flushesTyping, keys);

    public static RawInput SessionFlush(DateTimeOffset timeUtc) =>
        new(RawInputKind.Flush, 0, 0, 0, timeUtc, 0, false);

    public static RawInput ForegroundPoll(DateTimeOffset timeUtc) =>
        new(RawInputKind.Poll, 0, 0, 0, timeUtc, 0, false);

    public RawMouseInput AsMouse() => new(X, Y, Message, TimeUtc, ForegroundHwnd);
}
