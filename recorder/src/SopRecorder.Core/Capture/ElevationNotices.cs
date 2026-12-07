namespace SopRecorder.Core.Capture;

/// <summary>
/// One tray notice per elevated process for the life of the recorder.
/// </summary>
public sealed class ElevationNotices
{
    public const string Message = "This app runs as admin. Restart the recorder as admin to capture it.";

    private readonly HashSet<int> _seen = new();

    public string? Next(int processId, bool elevated)
    {
        if (!elevated || processId <= 0)
            return null;

        lock (_seen)
        {
            if (!_seen.Add(processId))
                return null;
        }

        return Message;
    }
}
