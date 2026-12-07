using System.Windows;
using System.Windows.Threading;

namespace SopRecorder.App;

/// <summary>
/// Tray process. No main window. Quit is the way out, after a clean stop.
/// </summary>
public partial class App : Application
{
    private RecorderShell? _shell;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        try
        {
            _shell = new RecorderShell();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "SOP Recorder");
            Shutdown();
            return;
        }

        _ = _shell.StartAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _shell?.Dispose();
        _shell = null;
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _shell?.Notify("SOP Recorder hit an error. " + e.Exception.Message);
        e.Handled = true;
    }
}
