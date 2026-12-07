namespace SopRecorder.Core.Session;

/// <summary>
/// <c>machine</c> in <c>session.json</c>.
/// </summary>
public sealed record MachineInfo(string Os, IReadOnlyList<MonitorInfo> Monitors);
