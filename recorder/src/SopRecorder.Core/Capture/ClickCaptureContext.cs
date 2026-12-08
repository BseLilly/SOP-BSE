using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// Window and monitor under a click. Produced on the worker, never inside the hook callback.
/// <see cref="ElevatedProcessId"/> is non-zero when that process is elevated and the recorder is not.
/// </summary>
public sealed record ClickCaptureContext(
    long RootHwnd,
    int ProcessId,
    string ProcessName,
    string WindowTitle,
    Bounds WindowBounds,
    bool IsRecorderWindow,
    bool PreferMonitorCapture,
    Bounds MonitorBounds,
    int MonitorId,
    double MonitorScale,
    Bounds VirtualScreenBounds,
    int ElevatedProcessId,
    string ForegroundProcessName = "");
