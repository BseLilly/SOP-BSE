namespace SopRecorder.Core.Capture;

/// <summary>
/// Which processes and Win32 window classes must not be sent a UI Automation query.
/// The class names are <c>GetClassName</c> results, not UIA class names.
/// </summary>
public static class UiaSurfacePolicy
{
    public const string RevitProcess = "Revit.exe";

    /// <summary>
    /// CefSharp / Chromium window classes hosted by Revit (the Home view).
    /// A UI Automation query into that view crashes Revit inside <c>libcef.dll</c>.
    /// </summary>
    public static readonly string[] UnsafeWindowClasses =
    [
        "Chrome_RenderWidgetHostHWND",
        "Chrome_WidgetWin_0",
        "Chrome_WidgetWin_1",
        "CefBrowserWindow",
        "Intermediate D3D Window",
    ];

    private static readonly HashSet<string> UnsafeClassSet = new(UnsafeWindowClasses, StringComparer.OrdinalIgnoreCase);

    public static bool IsGuarded(string? processName) =>
        ProcessNames.ForEvent(processName).Equals(RevitProcess, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when a lookup in this process would enter the CefSharp view.
    /// Other processes keep a full lookup, including when they use the same window classes.
    /// A null or empty class list is not unsafe: the caller did not identify the surface.
    /// </summary>
    public static bool IsUnsafe(string? processName, IReadOnlyList<string>? windowClasses)
    {
        if (!IsGuarded(processName) || windowClasses is null || windowClasses.Count == 0)
            return false;

        foreach (var name in windowClasses)
        {
            if (string.IsNullOrWhiteSpace(name))
                continue;
            if (UnsafeClassSet.Contains(name.Trim()))
                return true;
        }

        return false;
    }
}
