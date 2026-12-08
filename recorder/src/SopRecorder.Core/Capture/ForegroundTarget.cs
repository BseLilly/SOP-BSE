using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// Foreground window as seen by the worker. Produced outside the hook callback.
/// </summary>
public readonly record struct ForegroundTarget(
    bool IsRecorderWindow,
    string ProcessName,
    string WindowTitle,
    Bounds WindowBounds,
    long FocusHwnd = 0,
    IReadOnlyList<string>? WindowClasses = null);
