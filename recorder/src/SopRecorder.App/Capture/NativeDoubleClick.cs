using System.Runtime.InteropServices;
using SopRecorder.Core.Capture;

namespace SopRecorder.App;

/// <summary>
/// System double-click settings. Read when the capture service starts, not from the hook callback.
/// </summary>
internal static class NativeDoubleClick
{
    private const int SmCxDoubleClk = 36;
    private const int SmCyDoubleClk = 37;

    public static DoubleClickPolicy Read()
    {
        try
        {
            return DoubleClickPolicy.FromSystem(
                GetDoubleClickTime(),
                GetSystemMetrics(SmCxDoubleClk),
                GetSystemMetrics(SmCyDoubleClk));
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return DoubleClickPolicy.Default;
        }
    }

    [DllImport("user32.dll")]
    private static extern int GetDoubleClickTime();

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);
}
