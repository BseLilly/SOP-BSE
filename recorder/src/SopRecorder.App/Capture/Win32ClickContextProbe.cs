using System.Runtime.InteropServices;
using System.Text;
using SopRecorder.Core.Capture;
using SopRecorder.Core.Session;

namespace SopRecorder.App;

/// <summary>
/// Window, process, and monitor for a click. Runs on the worker, not in the hook callback.
/// Clicks on this process are the tray menu and the badge. A click-through badge is skipped
/// so the window under it is recorded. Taskbar and desktop stay, and are tagged explorer later.
/// </summary>
internal sealed class Win32ClickContextProbe : IClickContextProbe, IForegroundProbe
{
    private const uint GaParent = 1;
    private const uint GaRoot = 2;
    private const int ClassChainLimit = 8;
    private const uint GwHwndNext = 2;
    private const uint MonitorDefaultToNearest = 2;
    private const int GwlExStyle = -20;
    private const long WsExLayered = 0x00080000;
    private const long WsExTransparent = 0x00000020;
    private const int SmXVirtualScreen = 76;
    private const int SmYVirtualScreen = 77;
    private const int SmCxVirtualScreen = 78;
    private const int SmCyVirtualScreen = 79;
    private const int DwmWaCloaked = 14;
    private const int MdtEffectiveDpi = 0;

    private readonly ProcessElevation _elevation = new();
    private IReadOnlyList<MonitorInfo> _monitors = Array.Empty<MonitorInfo>();

    public void UseSessionMonitors(IReadOnlyList<MonitorInfo>? monitors)
    {
        _monitors = monitors ?? Array.Empty<MonitorInfo>();
    }

    public ForegroundTarget Probe(long foregroundHwnd)
    {
        try
        {
            var hwnd = foregroundHwnd == 0 ? GetForegroundWindow() : new IntPtr(foregroundHwnd);
            var root = RootOf(hwnd);
            if (root != IntPtr.Zero && IsOurProcess(root) && !IsClickThrough(root))
                return new ForegroundTarget(true, string.Empty, string.Empty, default);

            GetWindowThreadProcessId(root, out var processId);
            var focus = FocusedHwnd();
            var classHwnd = focus != IntPtr.Zero ? focus : root;
            var classRoot = focus != IntPtr.Zero ? RootOf(focus) : root;
            if (classRoot == IntPtr.Zero)
                classRoot = root;
            return new ForegroundTarget(
                false,
                ProcessName(processId),
                WindowTitle(root),
                WindowBounds(root),
                classHwnd.ToInt64(),
                ClassChain(classHwnd, classRoot));
        }
        catch (Exception)
        {
            return default;
        }
    }

    public ClickCaptureContext Probe(int x, int y, long foregroundHwnd)
    {
        try
        {
            return ProbeCore(x, y, foregroundHwnd);
        }
        catch (Exception)
        {
            return Fallback(x, y);
        }
    }

    private ClickCaptureContext ProbeCore(int x, int y, long foregroundHwnd)
    {
        var point = new NativePoint(x, y);
        var foreground = new IntPtr(foregroundHwnd);
        var hit = ResolveHit(point, foreground, out var recorderWindow);
        var root = RootOf(hit);
        if (root == IntPtr.Zero)
            root = RootOf(foreground);

        if (root != IntPtr.Zero && IsOurProcess(root) && !IsClickThrough(root))
            recorderWindow = true;

        GetWindowThreadProcessId(root, out var processId);
        var foregroundProcess = 0;
        if (foreground != IntPtr.Zero)
            GetWindowThreadProcessId(RootOf(foreground), out foregroundProcess);

        var title = recorderWindow ? string.Empty : WindowTitle(root);
        var processName = recorderWindow ? string.Empty : ProcessName(processId);
        var foregroundName = string.Empty;
        if (!recorderWindow && foregroundProcess > 0)
        {
            foregroundName = foregroundProcess == processId
                ? processName
                : ProcessName(foregroundProcess);
        }
        var windowBounds = WindowBounds(root);
        var nativeMonitor = MonitorAt(point);
        var matched = SessionMonitors.Select(
            new PixelPoint(x, y),
            nativeMonitor.Bounds,
            nativeMonitor.Scale,
            _monitors);
        var virtualBounds = VirtualScreen();
        var layered = HasStyle(root, WsExLayered);
        var zero = windowBounds.Width <= 0 || windowBounds.Height <= 0;
        var coversMonitor = Covers(windowBounds, matched.Bounds);
        var elevated = ElevatedProcess(processId, foregroundProcess);
        var classes = ClassChain(hit, root);

        return new ClickCaptureContext(
            root.ToInt64(),
            processId,
            processName,
            title,
            windowBounds,
            recorderWindow,
            layered || zero || coversMonitor,
            matched.Bounds.Width > 0 ? matched.Bounds : nativeMonitor.Bounds,
            matched.Id,
            matched.Scale,
            virtualBounds,
            elevated,
            foregroundName,
            hit.ToInt64(),
            classes);
    }

    private ClickCaptureContext Fallback(int x, int y)
    {
        var virtualBounds = SafeVirtualScreen();
        var matched = SessionMonitors.Select(new PixelPoint(x, y), virtualBounds, 1, _monitors);
        var monitor = matched.Bounds.Width > 0 ? matched.Bounds : virtualBounds;
        return new ClickCaptureContext(
            RootHwnd: 0,
            ProcessId: 0,
            ProcessName: string.Empty,
            WindowTitle: string.Empty,
            WindowBounds: default,
            IsRecorderWindow: false,
            PreferMonitorCapture: true,
            monitor,
            matched.Id,
            matched.Scale > 0 ? matched.Scale : 1,
            virtualBounds.Width > 0 ? virtualBounds : monitor,
            ElevatedProcessId: 0);
    }

    private int ElevatedProcess(int targetProcess, int foregroundProcess)
    {
        if (_elevation.IsOtherProcessElevated(targetProcess))
            return targetProcess;
        if (foregroundProcess != targetProcess && _elevation.IsOtherProcessElevated(foregroundProcess))
            return foregroundProcess;
        return 0;
    }

    private IntPtr ResolveHit(NativePoint point, IntPtr foreground, out bool recorderWindow)
    {
        recorderWindow = false;
        var hit = WindowFromPoint(point);
        if (hit == IntPtr.Zero)
            hit = foreground;

        if (hit == IntPtr.Zero || !IsOurProcess(hit))
            return hit;

        if (!IsClickThrough(hit))
        {
            recorderWindow = true;
            return hit;
        }

        var under = TopLevelUnder(point);
        if (under == IntPtr.Zero)
        {
            recorderWindow = true;
            return hit;
        }

        return under;
    }

    private IntPtr TopLevelUnder(NativePoint point)
    {
        var hwnd = GetTopWindow(IntPtr.Zero);
        var seen = 0;
        while (hwnd != IntPtr.Zero && seen < 300)
        {
            seen++;
            if (!IsOurProcess(hwnd) && IsWindowVisible(hwnd) && !IsCloaked(hwnd) && Contains(hwnd, point))
                return hwnd;
            hwnd = GetWindow(hwnd, GwHwndNext);
        }

        return IntPtr.Zero;
    }

    private static bool Contains(IntPtr hwnd, NativePoint point)
    {
        if (!GetWindowRect(hwnd, out var rect))
            return false;
        return point.X >= rect.Left && point.X < rect.Right && point.Y >= rect.Top && point.Y < rect.Bottom;
    }

    private static bool IsCloaked(IntPtr hwnd)
    {
        try
        {
            if (DwmGetWindowAttribute(hwnd, DwmWaCloaked, out var cloaked, sizeof(int)) != 0)
                return false;
            return cloaked != 0;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    private static IntPtr FocusedHwnd()
    {
        try
        {
            var info = new GuiThreadInfo { Size = Marshal.SizeOf<GuiThreadInfo>() };
            if (!GetGUIThreadInfo(0, ref info))
                return IntPtr.Zero;
            return info.Focus;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return IntPtr.Zero;
        }
    }

    /// <summary>
    /// Win32 class of the hit window, then each parent up to the root. No UI Automation.
    /// </summary>
    private static string[] ClassChain(IntPtr hit, IntPtr root)
    {
        try
        {
            var names = new List<string>(4);
            var current = hit != IntPtr.Zero ? hit : root;
            for (var i = 0; i < ClassChainLimit && current != IntPtr.Zero; i++)
            {
                var name = ClassName(current);
                if (name.Length > 0)
                    names.Add(name);
                if (current == root)
                    break;
                var parent = GetAncestor(current, GaParent);
                if (parent == IntPtr.Zero || parent == current)
                    break;
                current = parent;
            }

            return names.ToArray();
        }
        catch (Exception)
        {
            return [];
        }
    }

    private static string ClassName(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return string.Empty;
        var buffer = new StringBuilder(256);
        return GetClassName(hwnd, buffer, buffer.Capacity) > 0 ? buffer.ToString() : string.Empty;
    }

    private static IntPtr RootOf(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return IntPtr.Zero;
        var root = GetAncestor(hwnd, GaRoot);
        return root == IntPtr.Zero ? hwnd : root;
    }

    private static bool IsOurProcess(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return false;
        GetWindowThreadProcessId(hwnd, out var processId);
        return processId != 0 && processId == Environment.ProcessId;
    }

    private static bool IsClickThrough(IntPtr hwnd) => HasStyle(hwnd, WsExTransparent);

    private static bool HasStyle(IntPtr hwnd, long flag)
    {
        if (hwnd == IntPtr.Zero)
            return false;
        return (ExStyle(hwnd) & flag) != 0;
    }

    private static long ExStyle(IntPtr hwnd)
    {
        return IntPtr.Size == 8
            ? GetWindowLongPtr64(hwnd, GwlExStyle).ToInt64()
            : GetWindowLong32(hwnd, GwlExStyle);
    }

    private static string WindowTitle(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return string.Empty;
        var buffer = new StringBuilder(512);
        _ = GetWindowText(hwnd, buffer, buffer.Capacity);
        return buffer.ToString().Trim();
    }

    private static string ProcessName(int processId)
    {
        if (processId <= 0)
            return string.Empty;
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);
            return process.ProcessName ?? string.Empty;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return string.Empty;
        }
    }

    private static Bounds WindowBounds(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var rect))
            return default;
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0)
            return new Bounds(rect.Left, rect.Top, Math.Max(0, width), Math.Max(0, height));
        return new Bounds(rect.Left, rect.Top, width, height);
    }

    private static bool Covers(Bounds window, Bounds monitor)
    {
        if (window.Width <= 0 || window.Height <= 0 || monitor.Width <= 0 || monitor.Height <= 0)
            return false;
        long left = window.X;
        long top = window.Y;
        long right = left + window.Width;
        long bottom = top + window.Height;
        long monitorLeft = monitor.X;
        long monitorTop = monitor.Y;
        long monitorRight = monitorLeft + monitor.Width;
        long monitorBottom = monitorTop + monitor.Height;
        return left <= monitorLeft && top <= monitorTop && right >= monitorRight && bottom >= monitorBottom;
    }

    private static (Bounds Bounds, double Scale) MonitorAt(NativePoint point)
    {
        var monitor = MonitorFromPoint(point, MonitorDefaultToNearest);
        if (monitor == IntPtr.Zero)
            return (default, 1);

        var info = new MonitorInfoEx { Size = Marshal.SizeOf<MonitorInfoEx>() };
        if (!GetMonitorInfo(monitor, ref info))
            return (default, 1);

        var width = info.Monitor.Right - info.Monitor.Left;
        var height = info.Monitor.Bottom - info.Monitor.Top;
        if (width <= 0 || height <= 0)
            return (default, 1);

        return (new Bounds(info.Monitor.Left, info.Monitor.Top, width, height), ReadScale(monitor));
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

    private static Bounds VirtualScreen()
    {
        var bounds = new Bounds(
            GetSystemMetrics(SmXVirtualScreen),
            GetSystemMetrics(SmYVirtualScreen),
            GetSystemMetrics(SmCxVirtualScreen),
            GetSystemMetrics(SmCyVirtualScreen));
        return bounds.Width > 0 && bounds.Height > 0 ? bounds : new Bounds(0, 0, 1, 1);
    }

    private static Bounds SafeVirtualScreen()
    {
        try
        {
            return VirtualScreen();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return new Bounds(0, 0, 1, 1);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThreadInfo
    {
        public int Size;
        public int Flags;
        public IntPtr Active;
        public IntPtr Focus;
        public IntPtr Capture;
        public IntPtr MenuOwner;
        public IntPtr MoveSize;
        public IntPtr Caret;
        public NativeRect CaretRect;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;

        public NativePoint(int x, int y)
        {
            X = x;
            Y = y;
        }
    }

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
        public int Size;
        public NativeRect Monitor;
        public NativeRect Work;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Device;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(NativePoint point);

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern bool GetGUIThreadInfo(uint idThread, ref GuiThreadInfo info);

    [DllImport("user32.dll")]
    private static extern IntPtr GetTopWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint command);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowText(IntPtr hwnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MonitorInfoEx lpmi);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
}
