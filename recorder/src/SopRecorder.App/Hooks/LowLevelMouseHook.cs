using System.Runtime.InteropServices;
using System.Threading.Channels;
using SopRecorder.Core.Capture;

namespace SopRecorder.App;

/// <summary>
/// <c>WH_MOUSE_LL</c> on its own thread and message loop.
/// <see cref="OnMouse"/> copies the click and returns. It does not call UI Automation,
/// take a screenshot, touch the disk, or open a process.
/// </summary>
internal sealed class LowLevelMouseHook
{
    private const int WhMouseLl = 14;
    private const uint WmQuit = 0x0012;

    private readonly ChannelWriter<RawMouseInput> _writer;
    private readonly object _gate = new();
    private readonly ManualResetEventSlim _ready = new(false);
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _hook;
    private HookProc? _proc;
    private int _installed;

    public LowLevelMouseHook(ChannelWriter<RawMouseInput> writer)
    {
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
    }

    public bool Install()
    {
        lock (_gate)
        {
            if (_thread is { IsAlive: true })
                return Volatile.Read(ref _installed) == 1;

            _ready.Reset();
            Volatile.Write(ref _installed, 0);
            _thread = new Thread(Loop)
            {
                IsBackground = true,
                Name = "SopRecorder.MouseHook",
            };
            _thread.Start();
        }

        _ready.Wait();
        return Volatile.Read(ref _installed) == 1;
    }

    public void Uninstall()
    {
        Thread? thread;
        uint threadId;
        lock (_gate)
        {
            thread = _thread;
            threadId = _threadId;
            if (thread is null)
                return;
        }

        if (!_ready.IsSet)
            _ready.Wait(TimeSpan.FromSeconds(2));

        if (thread.IsAlive && threadId != 0)
            PostThreadMessage(threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);

        // If the thread is still in the callback, do not start a second hook over it.
        if (!thread.Join(TimeSpan.FromSeconds(2)))
            return;

        lock (_gate)
        {
            if (ReferenceEquals(_thread, thread))
                _thread = null;
        }

        _proc = null;
        Volatile.Write(ref _installed, 0);
    }

    private void Loop()
    {
        _threadId = GetCurrentThreadId();
        _proc = OnMouse;
        _hook = SetWindowsHookEx(WhMouseLl, _proc, GetModuleHandle(null), 0);
        Volatile.Write(ref _installed, _hook == IntPtr.Zero ? 2 : 1);
        _ready.Set();
        if (_hook == IntPtr.Zero)
            return;

        try
        {
            while (GetMessage(out var message, IntPtr.Zero, 0, 0) > 0)
            {
                TranslateMessage(ref message);
                DispatchMessage(ref message);
            }
        }
        finally
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }

    /// <summary>
    /// Fast path. Copies x, y, the message id, the time, and the foreground hwnd into the channel.
    /// <see cref="MouseMessageMap.IsButtonDown"/> is an integer compare so moves and wheels are not queued.
    /// </summary>
    private IntPtr OnMouse(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && lParam != IntPtr.Zero)
        {
            var message = unchecked((int)wParam.ToInt64());
            if (MouseMessageMap.IsButtonDown(message))
            {
                try
                {
                    var data = Marshal.PtrToStructure<MsLlHook>(lParam);
                    var foreground = GetForegroundWindow();
                    _writer.TryWrite(new RawMouseInput(
                        data.Point.X,
                        data.Point.Y,
                        message,
                        DateTimeOffset.UtcNow,
                        foreground.ToInt64()));
                }
                catch (Exception)
                {
                    // A failed copy drops this click. The next hook still runs.
                }
            }
        }

        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MsLlHook
    {
        public NativePoint Point;
        public int MouseData;
        public int Flags;
        public int Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeMessage
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int PointX;
        public int PointY;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern int GetMessage(out NativeMessage lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    private static extern bool TranslateMessage(ref NativeMessage lpMsg);

    [DllImport("user32.dll")]
    private static extern IntPtr DispatchMessage(ref NativeMessage lpMsg);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);
}
