namespace SopRecorder.Core.Session;

/// <summary>
/// <c>events[].window</c>. Title and process are window metadata, not typed text.
/// </summary>
public sealed record WindowInfo(string Title, string Process, Bounds Bounds);
