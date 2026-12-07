using System.Text.Json;

namespace SopRecorder.Core.Config;

/// <summary>
/// Hotkeys and the process blocklist. Other keys in <c>settings.json</c> (API url,
/// retention, screenshot format) are not read here. The file is not written.
/// A missing file uses the default hotkeys and the default blocklist.
/// </summary>
public sealed record RecorderSettings(HotkeyChord HotkeyRecord, HotkeyChord HotkeyPause, ProcessBlocklist Blocklist)
{
    public const int MaxFileBytes = 64 * 1024;

    public static RecorderSettings Defaults { get; } = new(
        HotkeyChord.RecordDefault,
        HotkeyChord.PauseDefault,
        ProcessBlocklist.Default);

    public static SettingsLoadResult Load(string settingsPath)
    {
        if (string.IsNullOrWhiteSpace(settingsPath) || !File.Exists(settingsPath))
            return new SettingsLoadResult(Defaults, null);

        string json;
        try
        {
            var info = new FileInfo(settingsPath);
            if (info.Length > MaxFileBytes)
            {
                return new SettingsLoadResult(
                    Defaults,
                    "settings.json is too large. Using Ctrl+Shift+R and Ctrl+Shift+P.");
            }

            json = File.ReadAllText(settingsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new SettingsLoadResult(
                Defaults,
                "Could not read settings.json. Using Ctrl+Shift+R and Ctrl+Shift+P.");
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return new SettingsLoadResult(
                    Defaults,
                    "settings.json is not an object. Using Ctrl+Shift+R and Ctrl+Shift+P.");
            }

            var record = ReadChord(document.RootElement, "hotkeyRecord", HotkeyChord.RecordDefault, out var recordNote);
            var pause = ReadChord(document.RootElement, "hotkeyPause", HotkeyChord.PauseDefault, out var pauseNote);
            var blocklist = ReadBlocklist(document.RootElement, out var blocklistNote);
            string? notice = JoinNotes(recordNote, pauseNote, blocklistNote);

            return new SettingsLoadResult(new RecorderSettings(record, pause, blocklist), notice);
        }
        catch (JsonException)
        {
            return new SettingsLoadResult(
                Defaults,
                "settings.json could not be read. Using Ctrl+Shift+R and Ctrl+Shift+P.");
        }
    }

    private static HotkeyChord ReadChord(JsonElement root, string name, HotkeyChord fallback, out string? notice)
    {
        notice = null;
        if (!TryProperty(root, name, out var value))
            return fallback;

        if (value.ValueKind == JsonValueKind.String && HotkeyChord.TryParse(value.GetString(), out var chord))
            return chord;

        notice = $"{name} in settings.json is not a usable hotkey. Using {fallback}.";
        return fallback;
    }

    private static ProcessBlocklist ReadBlocklist(JsonElement root, out string? notice)
    {
        notice = null;
        if (!TryProperty(root, "blocklist", out var value))
            return ProcessBlocklist.Default;

        if (value.ValueKind != JsonValueKind.Array)
        {
            notice = BlocklistNotice;
            return ProcessBlocklist.Default;
        }

        var names = new List<string>();
        foreach (var item in value.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
                continue;
            var text = item.GetString();
            if (!string.IsNullOrWhiteSpace(text))
                names.Add(text);
        }

        if (names.Count == 0 && value.GetArrayLength() > 0)
        {
            notice = BlocklistNotice;
            return ProcessBlocklist.Default;
        }

        return ProcessBlocklist.FromNames(names);
    }

    private static string? JoinNotes(string? recordNote, string? pauseNote, string? blocklistNote)
    {
        string? notice = null;
        if (recordNote is not null && pauseNote is not null)
            notice = recordNote + " " + pauseNote;
        else
            notice = recordNote ?? pauseNote;

        if (blocklistNote is null)
            return notice;
        return notice is null ? blocklistNote : notice + " " + blocklistNote;
    }

    private const string BlocklistNotice =
        "blocklist in settings.json is not a list of process names. Using KeePass.exe, 1Password.exe, Bitwarden.exe and LastPass.exe.";

    private static bool TryProperty(JsonElement root, string name, out JsonElement value)
    {
        foreach (var property in root.EnumerateObject())
        {
            if (property.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }

        value = default;
        return false;
    }
}
