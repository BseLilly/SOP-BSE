using System.Windows.Controls;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using SopRecorder.Core.Session;

namespace SopRecorder.App;

/// <summary>
/// Tray icon and menu. The icon is created with <see cref="Show"/> so a click cannot
/// arrive before this object is stored by the caller.
/// </summary>
internal sealed class RecorderTray : IDisposable
{
    private readonly TaskbarIcon _icon;
    private readonly MenuItem _record;
    private readonly MenuItem _pause;
    private readonly MenuItem _stop;
    private bool _shown;

    public RecorderTray(Func<Task> record, Func<Task> pauseResume, Func<Task> stop, Action openFolder, Func<Task> quit)
    {
        _record = Item("Record", record);
        _pause = Item("Pause", pauseResume);
        _stop = Item("Stop", stop);
        var open = new MenuItem { Header = "Open sessions folder" };
        open.Click += (_, _) => openFolder();
        var exit = Item("Quit", quit);

        var menu = new ContextMenu();
        menu.Items.Add(_record);
        menu.Items.Add(_pause);
        menu.Items.Add(_stop);
        menu.Items.Add(new Separator());
        menu.Items.Add(open);
        menu.Items.Add(exit);

        _icon = new TaskbarIcon
        {
            // Stable id so Windows remembers this icon for this executable.
            Id = Guid.Parse("c3a0b7e2-4f1d-4a6e-9b2c-7d5e1a8f6043"),
            ToolTipText = "SOP Recorder",
            ContextMenu = menu,
            MenuActivation = PopupActivationMode.LeftOrRightClick,
            Icon = TrayIconImage.Create(recording: false),
        };
    }

    public void Show()
    {
        if (_shown)
            return;
        _shown = true;
        _icon.ForceCreate(enablesEfficiencyMode: false);
    }

    public void Apply(SessionPhase phase)
    {
        var menu = SessionStateMachine.Menu(phase);
        _record.IsEnabled = menu.RecordEnabled;
        _pause.IsEnabled = menu.PauseResumeEnabled;
        _pause.Header = menu.PauseResumeLabel;
        _stop.IsEnabled = menu.StopEnabled;
        _icon.Icon = TrayIconImage.Create(SessionStateMachine.UsesRecordingTrayIcon(phase));
        _icon.ToolTipText = phase switch
        {
            SessionPhase.Recording => "SOP Recorder — recording",
            SessionPhase.Paused => "SOP Recorder — paused",
            _ => "SOP Recorder",
        };
    }

    public void Notify(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;
        if (message.Length > 240)
            message = message[..237] + "...";

        _icon.ShowNotification(
            "SOP Recorder",
            message,
            NotificationIcon.Warning,
            respectQuietTime: false);
    }

    public void Dispose()
    {
        _icon.Dispose();
    }

    private MenuItem Item(string header, Func<Task> action)
    {
        var item = new MenuItem { Header = header };
        item.Click += async (_, _) =>
        {
            try
            {
                await action().ConfigureAwait(true);
            }
            catch (Exception ex)
            {
                Notify(ex.Message);
            }
        };
        return item;
    }
}
