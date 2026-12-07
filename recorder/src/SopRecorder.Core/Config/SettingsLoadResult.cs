namespace SopRecorder.Core.Config;

/// <summary>
/// Hotkeys to use, plus an optional notice when the file had to be ignored or repaired.
/// A missing file has a null notice: the defaults are expected.
/// </summary>
public sealed record SettingsLoadResult(RecorderSettings Settings, string? Notice);
