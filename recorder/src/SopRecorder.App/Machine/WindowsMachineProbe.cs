using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using SopRecorder.Core.Session;

namespace SopRecorder.App;

/// <summary>
/// <see cref="MachineInfo"/> for the session header. Monitor bounds are physical pixels
/// (the process is Per-Monitor V2). Scale is DPI / 96. The OS string is the NT version
/// plus <c>DisplayVersion</c> from the registry when that value looks like <c>23H2</c>.
/// </summary>
internal static class WindowsMachineProbe
{
    private const int MonitorInfoPrimary = 1;
    private const int MdtEffectiveDpi = 0;

    public static MachineInfo Capture()
    {
        var found = new List<RawMonitor>();
        MonitorEnumProc callback = (hMonitor, _, _, _) =>
        {
            var info = new MonitorInfoEx
            {
                cbSize = Marshal.SizeOf<MonitorInfoEx>(),
                szDevice = string.Empty,
            };
            if (!GetMonitorInfo(hMonitor, ref info))
                return true;

            var width = info.rcMonitor.Right - info.rcMonitor.Left;
            var height = info.rcMonitor.Bottom - info.rcMonitor.Top;
            if (width <= 0 || height <= 0)
                return true;

            found.Add(new RawMonitor(
                new Bounds(info.rcMonitor.Left, info.rcMonitor.Top, width, height),
                ReadScale(hMonitor),
                (info.dwFlags & MonitorInfoPrimary) != 0));
            return true;
        };

        if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero) || found.Count == 0)
            throw new InvalidOperationException("No monitors were found.");

        GC.KeepAlive(callback);
        found.Sort(static (a, b) =>
        {
            var primary = (a.Primary ? 0 : 1).CompareTo(b.Primary ? 0 : 1);
            if (primary != 0)
                return primary;
            var top = a.Bounds.Y.CompareTo(b.Bounds.Y);
            return top != 0 ? top : a.Bounds.X.CompareTo(b.Bounds.X);
        });

        var monitors = new MonitorInfo[found.Count];
        for (var i = 0; i < found.Count; i++)
            monitors[i] = new MonitorInfo(i, found[i].Bounds, found[i].Scale);

        return new MachineInfo(DescribeOs(), monitors);
    }

    private static double ReadScale(IntPtr monitor)
    {
        try
        {
            if (GetDpiForMonitor(monitor, MdtEffectiveDpi, out var dpiX, out _) == 0 && dpiX > 0)
                return dpiX / 96.0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
        }

        return 1;
    }

    private static string DescribeOs()
    {
        var version = Environment.OSVersion.Version;
        var text = string.Format(CultureInfo.InvariantCulture, "Windows {0}.{1}.{2}", version.Major, version.Minor, version.Build);
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            if (key?.GetValue("DisplayVersion") is string display && IsDisplayVersion(display))
                text += " " + display;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return text;
    }

    private static bool IsDisplayVersion(string value)
    {
        if (value.Length is < 2 or > 16)
            return false;
        foreach (var c in value)
        {
            if (c is not ((>= '0' and <= '9') or (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or '.'))
                return false;
        }

        return true;
    }

    private readonly record struct RawMonitor(Bounds Bounds, double Scale, bool Primary);

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdc, IntPtr lprc, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfoEx
    {
        public int cbSize;
        public NativeRect rcMonitor;
        public NativeRect rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfoEx lpmi);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);
}
