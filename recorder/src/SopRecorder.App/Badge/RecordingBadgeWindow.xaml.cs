using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;

namespace SopRecorder.App;

/// <summary>
/// Always-on-top, click-through badge. Hidden while idle.
/// Closing is cancelled until shutdown so the badge cannot be dismissed while recording.
/// </summary>
public partial class RecordingBadgeWindow : Window
{
    private IntPtr _hwnd;
    private bool _exclusionAttempted;
    private bool _allowClose;

    public RecordingBadgeWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => OnHandleReady();
    }

    public string? CaptureExclusionNote { get; private set; }

    public void Prepare()
    {
        if (_hwnd != IntPtr.Zero)
            return;
        _ = new WindowInteropHelper(this).EnsureHandle();
    }

    public void ShowFor(string text)
    {
        Prepare();
        Caption.Text = text;
        if (Content is FrameworkElement content)
        {
            content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var area = SystemParameters.WorkArea;
            Left = area.Left + Math.Max(0, (area.Width - content.DesiredSize.Width) / 2);
            Top = area.Top + 12;
        }

        Topmost = true;
        ShowActivated = false;
        Show();
        if (_hwnd != IntPtr.Zero)
            BadgeWindowStyles.ApplyClickThrough(_hwnd);
    }

    public void Conceal()
    {
        if (IsVisible)
            Hide();
    }

    public void AllowShutdown()
    {
        _allowClose = true;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
            e.Cancel = true;
        base.OnClosing(e);
    }

    private void OnHandleReady()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        _hwnd = hwnd;
        BadgeWindowStyles.ApplyClickThrough(hwnd);
        if (_exclusionAttempted)
            return;

        _exclusionAttempted = true;
        if (!BadgeWindowStyles.TryExcludeFromCapture(hwnd))
        {
            CaptureExclusionNote =
                "The recording badge is visible, but this Windows version could not hide it from screenshots.";
        }
    }
}
