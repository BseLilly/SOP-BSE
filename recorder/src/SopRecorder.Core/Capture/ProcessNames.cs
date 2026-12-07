namespace SopRecorder.Core.Capture;

public static class ProcessNames
{
    /// <summary>
    /// Taskbar and desktop clicks stay in the log and are tagged <c>explorer.exe</c>.
    /// </summary>
    public static string ForEvent(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
            return string.Empty;

        var trimmed = processName.Trim();
        if (trimmed.Equals("explorer", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase))
        {
            return "explorer.exe";
        }

        if (trimmed.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            return trimmed;

        return trimmed + ".exe";
    }
}
