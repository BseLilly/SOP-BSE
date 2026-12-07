namespace SopRecorder.Core.Session;

/// <summary>
/// One session folder whose crash recovery threw. Startup reports it and continues.
/// </summary>
public sealed record RecoveryFailure(string SessionDirectory, string Message);
