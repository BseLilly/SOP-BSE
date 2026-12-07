using System.Runtime.InteropServices;

namespace SopRecorder.App;

/// <summary>
/// Click-through and capture-exclusion styles for the recording badge.
/// </summary>
internal static class BadgeWindowStyles
{
    public const int GwlExStyle = -20;
    public const int WsExTransparent = 0x00000020;
    public const int WsExToolWindow = 0x00000080;
    public const int WsExLayered = 0x00080000;
    public const int WsExNoActivate = 0x08000000;
    public const uint WdaExcludeFromCapture = 0x11;

    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpFrameChanged = 0x0020;
    private static readonly IntPtr HwndTopMost = new(-1);

    public static void ApplyClickThrough(IntPtr hwnd)
    {
        var ex = GetExStyle(hwnd).ToInt64();
        var updated = ex | WsExTransparent | WsExLayered | WsExToolWindow | WsExNoActivate;
        SetExStyle(hwnd, new IntPtr(updated));
        SetWindowPos(hwnd, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate | SwpFrameChanged);
    }

    /// <summary>
    /// False on older Windows, where <c>WDA_EXCLUDEFROMCAPTURE</c> is not accepted.
    /// The badge stays visible either way.
    /// </summary>
    public static bool TryExcludeFromCapture(IntPtr hwnd)
    {
        try
        {
            return SetWindowDisplayAffinity(hwnd, WdaExcludeFromCapture);
        }
        catch (EntryPointNotFoundException)
        {
            return false;
        }
        catch (DllNotFoundException)
        {
            return false;
        }
    }

    private static IntPtr GetExStyle(IntPtr hwnd)
    {
        return IntPtr.Size == 8
            ? GetWindowLongPtr64(hwnd, GwlExStyle)
            : new IntPtr(GetWindowLong32(hwnd, GwlExStyle));
    }

    private static void SetExStyle(IntPtr hwnd, IntPtr style)
    {
        if (IntPtr.Size == 8)
            SetWindowLongPtr64(hwnd, GwlExStyle, style);
        else
            SetWindowLong32(hwnd, GwlExStyle, style.ToInt32());
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong32(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr64(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);
}
