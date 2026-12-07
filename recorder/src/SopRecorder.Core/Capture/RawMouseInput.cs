namespace SopRecorder.Core.Capture;

/// <summary>
/// What the low-level mouse hook copies into the channel. Nothing else.
/// </summary>
public readonly record struct RawMouseInput(
    int X,
    int Y,
    int Message,
    DateTimeOffset TimeUtc,
    long ForegroundHwnd);
