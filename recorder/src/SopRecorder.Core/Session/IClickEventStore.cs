namespace SopRecorder.Core.Session;

/// <summary>
/// Persists one click while the session is recording.
/// Returns null, and writes nothing, when the session is paused or idle.
/// </summary>
public interface IClickEventStore
{
    Task<SessionEvent?> CommitClickAsync(
        SessionEvent sessionEvent,
        ReadOnlyMemory<byte>? newScreenshotPng,
        CancellationToken cancellationToken = default);
}
