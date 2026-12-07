using SopRecorder.Core.Config;

namespace SopRecorder.Tests;

public class RecorderSettingsTests
{
    [Fact]
    public void Missing_settings_file_uses_default_hotkeys()
    {
        using var root = new TempSessionRoot();
        var path = Path.Combine(root.Path, "settings.json");

        var loaded = RecorderSettings.Load(path);

        Assert.Null(loaded.Notice);
        Assert.Equal(HotkeyChord.RecordDefault, loaded.Settings.HotkeyRecord);
        Assert.Equal(HotkeyChord.PauseDefault, loaded.Settings.HotkeyPause);
        Assert.Equal("Ctrl+Shift+R", loaded.Settings.HotkeyRecord.ToString());
        Assert.Equal("Ctrl+Shift+P", loaded.Settings.HotkeyPause.ToString());
    }

    [Fact]
    public void Settings_file_overrides_only_the_hotkeys_it_sets()
    {
        using var root = new TempSessionRoot();
        var path = Path.Combine(root.Path, "settings.json");
        File.WriteAllText(path, """
            {
              "apiBaseUrl": "https://sop.example.com",
              "hotkeyRecord": "alt+f9",
              "blocklist": ["KeePass.exe"],
              "keepLocalDays": 7
            }
            """);

        var loaded = RecorderSettings.Load(path);

        Assert.Null(loaded.Notice);
        Assert.Equal(HotkeyChord.Parse("Alt+F9"), loaded.Settings.HotkeyRecord);
        Assert.Equal(HotkeyChord.PauseDefault, loaded.Settings.HotkeyPause);
    }

    [Fact]
    public void Invalid_hotkey_falls_back_to_the_default_for_that_chord()
    {
        using var root = new TempSessionRoot();
        var path = Path.Combine(root.Path, "settings.json");
        File.WriteAllText(path, """
            { "hotkeyRecord": "R", "HotkeyPause": "Ctrl+Shift+P" }
            """);

        var loaded = RecorderSettings.Load(path);

        Assert.Equal(HotkeyChord.RecordDefault, loaded.Settings.HotkeyRecord);
        Assert.Equal(HotkeyChord.PauseDefault, loaded.Settings.HotkeyPause);
        Assert.NotNull(loaded.Notice);
        Assert.Contains("hotkeyRecord", loaded.Notice);
        Assert.DoesNotContain("\"R\"", loaded.Notice);
    }

    [Fact]
    public void Unreadable_settings_json_uses_defaults()
    {
        using var root = new TempSessionRoot();
        var path = Path.Combine(root.Path, "settings.json");
        File.WriteAllText(path, "{");

        var loaded = RecorderSettings.Load(path);

        Assert.Equal(RecorderSettings.Defaults, loaded.Settings);
        Assert.NotNull(loaded.Notice);
    }

    [Fact]
    public void Hotkey_text_accepts_any_modifier_order()
    {
        Assert.True(HotkeyChord.TryParse("Shift + Ctrl + r", out var parsed));
        Assert.Equal(HotkeyChord.RecordDefault, parsed);
        Assert.Equal("Ctrl+Shift+R", parsed!.ToString());
        Assert.Equal(HotkeyChord.Parse("Control+Shift+R"), HotkeyChord.RecordDefault);

        Assert.False(HotkeyChord.TryParse("Ctrl", out _));
        Assert.False(HotkeyChord.TryParse("R", out _));
        Assert.False(HotkeyChord.TryParse("Ctrl+Shift", out _));
        Assert.False(HotkeyChord.TryParse("Ctrl+Hello", out _));
        Assert.False(HotkeyChord.TryParse("Ctrl+Shift+R+S", out _));
        Assert.False(HotkeyChord.TryParse("", out _));
    }

    [Fact]
    public void Recorder_paths_live_under_SopRecorder()
    {
        var root = Path.Combine("C:", "Users", "ada", "AppData", "Local");
        Assert.Equal(
            Path.Combine(root, "SopRecorder", "settings.json"),
            RecorderPaths.SettingsFile(root));
        Assert.Equal(
            Path.Combine(root, "SopRecorder", "sessions"),
            RecorderPaths.SessionsDirectory(root));
    }
}
