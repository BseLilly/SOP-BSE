using System.Runtime.InteropServices;
using System.Threading.Channels;
using SopRecorder.Core.Capture;
using SopRecorder.Core.Config;
using SopRecorder.Core.Session;

namespace SopRecorder.App;

/// <summary>
/// <c>WH_MOUSE_LL</c> and <c>WH_KEYBOARD_LL</c> on one thread and one message loop.
/// Both callbacks copy a few integers into the channel and return. They do not call
/// UI Automation, take a screenshot, touch the disk, or open a process.
/// A plain character is enqueued as a typing marker with no virtual key and no scan code.
/// </summary>
internal sealed class LowLevelInputHook
{
    private const int WhKeyboardLl = 13;
    private const int WhMouseLl = 14;
    private const uint WmQuit = 0x0012;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const int LlkfInjected = 0x10;
    private const int LlkfAltDown = 0x20;
    private const int LlkfUp = 0x80;

    private readonly ChannelWriter<RawInput> _writer;
    private readonly HotkeyChord _record;
    private readonly HotkeyChord _pause;
    private readonly object _gate = new();
    private readonly ManualResetEventSlim _ready = new(false);
    private Thread? _thread;
    private uint _threadId;
    private IntPtr _mouseHook;
    private IntPtr _keyboardHook;
    private HookProc? _mouseProc;
    private HookProc? _keyboardProc;
    private int _installed;
    private int _repeatVk;

    public LowLevelInputHook(ChannelWriter<RawInput> writer, HotkeyChord record, HotkeyChord pause)
    {
        _writer = writer ?? throw new ArgumentNullException(nameof(writer));
        _record = record ?? throw new ArgumentNullException(nameof(record));
        _pause = pause ?? throw new ArgumentNullException(nameof(pause));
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
                Name = "SopRecorder.InputHook",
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

        // If the thread is still in a callback, do not start a second hook over it.
        if (!thread.Join(TimeSpan.FromSeconds(2)))
            return;

        lock (_gate)
        {
            if (ReferenceEquals(_thread, thread))
                _thread = null;
        }

        _mouseProc = null;
        _keyboardProc = null;
        Volatile.Write(ref _installed, 0);
    }

    private void Loop()
    {
        _threadId = GetCurrentThreadId();
        _mouseProc = OnMouse;
        _keyboardProc = OnKeyboard;
        var module = GetModuleHandle(null);
        _mouseHook = SetWindowsHookEx(WhMouseLl, _mouseProc, module, 0);
        _keyboardHook = SetWindowsHookEx(WhKeyboardLl, _keyboardProc, module, 0);
        var installed = _mouseHook != IntPtr.Zero && _keyboardHook != IntPtr.Zero;
        if (!installed)
            ReleaseHooks();
        Volatile.Write(ref _installed, installed ? 1 : 2);
        _ready.Set();
        if (!installed)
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
            ReleaseHooks();
        }
    }

    private void ReleaseHooks()
    {
        if (_mouseHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
        }

        if (_keyboardHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = IntPtr.Zero;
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
                    _writer.TryWrite(RawInput.MouseDown(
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

        return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    /// <summary>
    /// Fast path. Copies flags and the foreground hwnd. A plain character is queued as a typing
    /// marker: its virtual key and scan code stay in this stack frame and are not written, logged, or stored.
    /// Modifier state is <see cref="ReadModifiers"/> (<c>GetAsyncKeyState</c> plus the Alt-down flag).
    /// No UI Automation, screenshot, or disk I/O.
    /// </summary>
    private IntPtr OnKeyboard(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && lParam != IntPtr.Zero)
        {
            try
            {
                var message = unchecked((int)wParam.ToInt64());
                var data = Marshal.PtrToStructure<KbLlHook>(lParam);
                var keyUp = message is WmKeyUp or WmSysKeyUp || (data.Flags & LlkfUp) != 0;
                if (keyUp)
                {
                    if (_repeatVk == data.VkCode)
                        _repeatVk = 0;
                }
                else if (message is WmKeyDown or WmSysKeyDown)
                {
                    var repeat = _repeatVk == data.VkCode;
                    _repeatVk = data.VkCode;
                    var modifiers = ReadModifiers(data.Flags);
                    var decision = KeyInputClassifier.Classify(
                        data.VkCode,
                        modifiers,
                        repeat,
                        (data.Flags & LlkfInjected) != 0,
                        isKeyUp: false,
                        _record,
                        _pause);
                    if (decision.Kind == KeyKind.Typing)
                    {
                        var foreground = GetForegroundWindow();
                        _writer.TryWrite(RawInput.TypingKey(DateTimeOffset.UtcNow, foreground.ToInt64()));
                    }
                    else if (decision.Kind == KeyKind.Combo
                        && KeyComboFormat.TryFormat(data.VkCode, modifiers, out var keys)
                        && ComboKeys.IsValid(keys))
                    {
                        // The virtual key stays in this frame. The channel gets the shortcut string only.
                        var foreground = GetForegroundWindow();
                        _writer.TryWrite(RawInput.ComboKey(
                            DateTimeOffset.UtcNow,
                            foreground.ToInt64(),
                            decision.FlushesTyping,
                            keys));
                    }
                }
            }
            catch (Exception)
            {
                // A failed copy drops this key. The next hook still runs.
            }
        }

        return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private static KeyModifiers ReadModifiers(int flags)
    {
        var ctrl = IsDown(0x11) || IsDown(0xA2) || IsDown(0xA3);
        var alt = IsDown(0x12) || IsDown(0xA4) || IsDown(0xA5) || (flags & LlkfAltDown) != 0;
        var shift = IsDown(0x10) || IsDown(0xA0) || IsDown(0xA1);
        var win = IsDown(0x5B) || IsDown(0x5C);
        return new KeyModifiers(ctrl, alt, shift, win);
    }

    private static bool IsDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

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
    private struct KbLlHook
    {
        public int VkCode;
        public int ScanCode;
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
    private static extern short GetAsyncKeyState(int vKey);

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
