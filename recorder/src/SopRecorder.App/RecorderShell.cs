using System.Globalization;
using System.IO;
using System.Windows;
using SopRecorder.Core.Config;
using SopRecorder.Core.Session;

namespace SopRecorder.App;

/// <summary>
/// Tray, badge, hotkeys, and the one <see cref="RecordingSession"/>.
/// </summary>
internal sealed class RecorderShell : IDisposable
{
    private readonly string _sessionsRoot;
    private readonly string _settingsPath;
    private readonly string _version;
    private readonly RecordingSession _session = new();
    private readonly CancellationTokenSource _lifetime = new();
    private RecorderTray? _tray;
    private RecordingBadgeWindow? _badge;
    private GlobalHotkeyService? _hotkeys;
    private ClickCaptureService? _clicks;
    private IReadOnlyList<MonitorInfo> _monitors = Array.Empty<MonitorInfo>();
    private bool _blockedApp;
    private int _disposed;

    public RecorderShell()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local))
            throw new InvalidOperationException("The recorder could not find Local AppData, so it has nowhere to save sessions.");

        _sessionsRoot = RecorderPaths.SessionsDirectory(local);
        _settingsPath = RecorderPaths.SettingsFile(local);
        _version = AppVersion.Current();
    }

    public async Task StartAsync()
    {
        try
        {
            await StartCoreAsync().ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            var notified = false;
            try
            {
                if (_tray is not null)
                {
                    Notify(ex.Message);
                    notified = true;
                }
            }
            catch (Exception)
            {
                notified = false;
            }

            if (notified)
                return;

            MessageBox.Show(ex.Message, "SOP Recorder");
            Application.Current?.Shutdown();
        }
    }

    public void Notify(string message) => _tray?.Notify(message);

    private void NotifyFromAnyThread(string message)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            Notify(message);
            return;
        }

        dispatcher.BeginInvoke(() => Notify(message));
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return;

        try
        {
            _lifetime.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        try
        {
            _clicks?.DrainAsync().GetAwaiter().GetResult();
        }
        catch (Exception)
        {
        }

        try
        {
            if (_session.Phase != SessionPhase.Idle)
                _session.StopAsync(DateTimeOffset.UtcNow).GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // The next launch recovers a folder left without session.json.
        }

        _hotkeys?.Dispose();
        _clicks?.Dispose();
        _clicks = null;
        if (_badge is not null)
        {
            _badge.AllowShutdown();
            if (_badge.IsLoaded)
                _badge.Close();
        }

        _tray?.Dispose();

        try
        {
            _session.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        catch (Exception)
        {
        }
    }

    private async Task StartCoreAsync()
    {
        // Recovery finishes before the tray exists, so it cannot publish session.json
        // over a session the user just started from the menu.
        var notices = new List<string>();
        var settings = RecorderSettings.Load(_settingsPath);

        try
        {
            Directory.CreateDirectory(_sessionsRoot);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            notices.Add("Could not create the sessions folder. " + ex.Message);
        }

        try
        {
            var failures = await RecoveryScan.RecoverPendingAsync(_sessionsRoot, _lifetime.Token).ConfigureAwait(true);
            if (failures.Count == 1)
                notices.Add("Could not recover " + Path.GetFileName(failures[0].SessionDirectory) + ". " + failures[0].Message);
            else if (failures.Count > 1)
                notices.Add("Could not recover " + failures.Count.ToString(CultureInfo.InvariantCulture) + " sessions.");
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            notices.Add("Could not scan sessions for recovery. " + ex.Message);
        }

        if (_lifetime.IsCancellationRequested)
            return;

        _badge = new RecordingBadgeWindow();
        _badge.Prepare();
        if (_badge.CaptureExclusionNote is not null)
            notices.Insert(0, _badge.CaptureExclusionNote);

        if (settings.Notice is not null)
            notices.Add(settings.Notice);

        _clicks = new ClickCaptureService(
            _session,
            NotifyFromAnyThread,
            settings.Settings.Blocklist,
            settings.Settings.HotkeyRecord,
            settings.Settings.HotkeyPause,
            OnBlockedChanged);
        _tray = new RecorderTray(RecordAsync, PauseResumeAsync, StopAsync, OpenSessions, QuitAsync);
        _tray.Show();

        _hotkeys = new GlobalHotkeyService(OnHotkey);
        notices.AddRange(_hotkeys.Register(settings.Settings));

        ApplyPhase();
        if (notices.Count > 0)
            Notify(string.Join(" ", notices));
    }

    private void OnHotkey(HotkeyKind kind)
    {
        var task = kind == HotkeyKind.RecordStop ? RecordStopAsync() : PauseResumeAsync();
        _ = task;
    }

    private Task RecordStopAsync()
    {
        return SessionStateMachine.RecordStopToggle(_session.Phase) switch
        {
            SessionCommand.Record => RecordAsync(),
            SessionCommand.Stop => StopAsync(),
            _ => Task.CompletedTask,
        };
    }

    private async Task RecordAsync()
    {
        if (_session.Phase != SessionPhase.Idle)
            return;

        try
        {
            var machine = WindowsMachineProbe.Capture();
            _monitors = machine.Monitors;
            await _session.RecordAsync(
                _sessionsRoot,
                Guid.NewGuid(),
                _version,
                DateTimeOffset.UtcNow,
                machine).ConfigureAwait(true);
            _blockedApp = false;
            if (_clicks is not null && !_clicks.InstallHook(_monitors))
                Notify("Could not start input capture. Clicks and keys in this recording will not be saved.");
            ApplyPhase();
        }
        catch (InvalidOperationException) when (_session.Phase != SessionPhase.Idle)
        {
            ApplyPhase();
        }
        catch (Exception ex)
        {
            ApplyPhase();
            Notify("Could not start recording. " + ex.Message);
        }
    }

    private async Task PauseResumeAsync()
    {
        var command = SessionStateMachine.PauseResumeToggle(_session.Phase);
        if (command is null)
            return;

        try
        {
            if (command == SessionCommand.Pause)
            {
                // Flush typing while the session is still Recording, then pause.
                if (_clicks is not null)
                    await _clicks.DrainAsync().ConfigureAwait(true);
                await _session.PauseAsync().ConfigureAwait(true);
            }
            else
            {
                await _session.ResumeAsync().ConfigureAwait(true);
                if (_clicks is not null && !_clicks.InstallHook(_monitors))
                    Notify("Could not start input capture. Clicks and keys will not be saved.");
            }

            ApplyPhase();
        }
        catch (InvalidOperationException)
        {
            ApplyPhase();
        }
    }

    private async Task StopAsync()
    {
        if (_session.Phase == SessionPhase.Idle)
            return;

        try
        {
            if (_clicks is not null)
                await _clicks.DrainAsync().ConfigureAwait(true);
            await _session.StopAsync(DateTimeOffset.UtcNow).ConfigureAwait(true);
            ApplyPhase();
        }
        catch (InvalidOperationException) when (_session.Phase == SessionPhase.Idle)
        {
            ApplyPhase();
        }
        catch (Exception ex)
        {
            ApplyPhase();
            Notify("Could not stop the recording. " + ex.Message);
        }
    }

    private async Task QuitAsync()
    {
        try
        {
            if (_clicks is not null)
                await _clicks.DrainAsync().ConfigureAwait(true);
            if (_session.Phase != SessionPhase.Idle)
                await _session.StopAsync(DateTimeOffset.UtcNow).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            Notify("The recording could not be stopped. " + ex.Message);
        }

        _clicks?.Dispose();
        _clicks = null;

        _badge?.AllowShutdown();
        _hotkeys?.Dispose();
        _hotkeys = null;
        Application.Current?.Shutdown();
    }

    private void OpenSessions()
    {
        try
        {
            Directory.CreateDirectory(_sessionsRoot);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = _sessionsRoot,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            Notify("Could not open the sessions folder. " + ex.Message);
        }
    }

    private void OnBlockedChanged(bool blocked)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            ApplyBlocked(blocked);
            return;
        }

        dispatcher.BeginInvoke(() => ApplyBlocked(blocked));
    }

    private void ApplyBlocked(bool blocked)
    {
        if (_blockedApp == blocked)
            return;
        _blockedApp = blocked;
        if (_session.Phase == SessionPhase.Recording)
            ApplyPhase();
    }

    private void ApplyPhase()
    {
        var phase = _session.Phase;
        _tray?.Apply(phase);
        if (_badge is null)
            return;

        var text = SessionStateMachine.BadgeText(phase, _blockedApp);
        if (text is null)
        {
            _blockedApp = false;
            _badge.Conceal();
        }
        else
        {
            _badge.ShowFor(text);
        }
    }
}
