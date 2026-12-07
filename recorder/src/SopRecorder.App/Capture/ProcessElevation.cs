using System.Runtime.InteropServices;

namespace SopRecorder.App;

/// <summary>
/// <c>OpenProcessToken</c> + <c>TokenElevation</c>. A failure means "not elevated"
/// so a protected process does not raise the admin notice.
/// </summary>
internal sealed class ProcessElevation
{
    private const uint ProcessQueryLimitedInformation = 0x1000;
    private const uint TokenQuery = 0x0008;
    private const int TokenElevationClass = 20;

    private readonly Dictionary<int, bool> _cache = new();
    private readonly bool _recorderIsElevated;

    public ProcessElevation()
    {
        try
        {
            _recorderIsElevated = QueryCurrent();
        }
        catch (Exception)
        {
            _recorderIsElevated = false;
        }
    }

    public bool RecorderIsElevated => _recorderIsElevated;

    public bool IsOtherProcessElevated(int processId)
    {
        if (_recorderIsElevated || processId <= 0 || processId == Environment.ProcessId)
            return false;

        lock (_cache)
        {
            if (_cache.TryGetValue(processId, out var known))
                return known;
        }

        var elevated = QueryProcess(processId);
        lock (_cache)
            _cache[processId] = elevated;
        return elevated;
    }

    private static bool QueryCurrent()
    {
        var process = GetCurrentProcess();
        return QueryToken(process, closeProcess: false);
    }

    private static bool QueryProcess(int processId)
    {
        try
        {
            var process = OpenProcess(ProcessQueryLimitedInformation, false, processId);
            if (process == IntPtr.Zero)
                return false;
            return QueryToken(process, closeProcess: true);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool QueryToken(IntPtr process, bool closeProcess)
    {
        try
        {
            if (!OpenProcessToken(process, TokenQuery, out var token))
                return false;

            try
            {
                var elevation = new TokenElevation();
                var size = Marshal.SizeOf<TokenElevation>();
                if (!GetTokenInformation(token, TokenElevationClass, ref elevation, size, out _))
                    return false;
                return elevation.TokenIsElevated != 0;
            }
            finally
            {
                CloseHandle(token);
            }
        }
        finally
        {
            if (closeProcess)
                CloseHandle(process);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct TokenElevation
    {
        public int TokenIsElevated;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool OpenProcessToken(IntPtr processHandle, uint desiredAccess, out IntPtr tokenHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(
        IntPtr tokenHandle,
        int tokenInformationClass,
        ref TokenElevation tokenInformation,
        int tokenInformationLength,
        out int returnLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);
}
