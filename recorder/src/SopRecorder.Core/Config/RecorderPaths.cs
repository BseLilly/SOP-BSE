namespace SopRecorder.Core.Config;

/// <summary>
/// Paths under <c>%LOCALAPPDATA%\SopRecorder</c>. The caller passes the Local AppData directory
/// so this stays testable off Windows.
/// </summary>
public static class RecorderPaths
{
    public const string FolderName = "SopRecorder";

    public const string SettingsFileName = "settings.json";

    public const string SessionsFolderName = "sessions";

    public static string AppDirectory(string localAppData)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(localAppData);
        return Path.Combine(localAppData, FolderName);
    }

    public static string SettingsFile(string localAppData) =>
        Path.Combine(AppDirectory(localAppData), SettingsFileName);

    public static string SessionsDirectory(string localAppData) =>
        Path.Combine(AppDirectory(localAppData), SessionsFolderName);
}
