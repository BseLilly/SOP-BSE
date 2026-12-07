namespace SopRecorder.Core.Session;

/// <summary>
/// One entry of <c>machine.monitors</c>. <see cref="Bounds"/> are physical pixels.
/// <see cref="Scale"/> is the monitor DPI factor (1 = 100%, 1.25 = 125%, 1.5 = 150%, 2 = 200%).
/// </summary>
public sealed record MonitorInfo(int Id, Bounds Bounds, double Scale);
