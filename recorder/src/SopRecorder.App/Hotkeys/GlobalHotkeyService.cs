using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using SopRecorder.Core.Config;

namespace SopRecorder.App;

internal enum HotkeyKind
{
    RecordStop,
    PauseResume,
}

/// <summary>
/// Registers the two global hotkeys. A failed <c>RegisterHotKey</c> is reported
/// as a notice string and does not throw.
/// </summary>
internal sealed class GlobalHotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;
    private const uint ModNoRepeat = 0x4000;
    private const int IdRecord = 1;
    private const int IdPause = 2;

    private readonly HwndSource _source;
    private readonly Action<HotkeyKind> _onHotkey;
    private bool _recordRegistered;
    private bool _pauseRegistered;
    private bool _disposed;

    public GlobalHotkeyService(Action<HotkeyKind> onHotkey)
    {
        _onHotkey = onHotkey;
        var parameters = new HwndSourceParameters("SopRecorder.Hotkeys")
        {
            Width = 0,
            Height = 0,
            PositionX = 0,
            PositionY = 0,
            WindowStyle = unchecked((int)0x80000000),
            ExtendedWindowStyle = 0x00000080 | 0x08000000,
        };
        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    public IReadOnlyList<string> Register(RecorderSettings settings)
    {
        var notes = new List<string>();
        if (settings.HotkeyRecord == settings.HotkeyPause)
        {
            notes.Add($"Record and pause are both {settings.HotkeyRecord}. Only the record hotkey was registered.");
            TryRegister(IdRecord, settings.HotkeyRecord, notes);
            return notes;
        }

        TryRegister(IdRecord, settings.HotkeyRecord, notes);
        TryRegister(IdPause, settings.HotkeyPause, notes);
        return notes;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        if (_source.Handle != IntPtr.Zero)
        {
            if (_recordRegistered)
                UnregisterHotKey(_source.Handle, IdRecord);
            if (_pauseRegistered)
                UnregisterHotKey(_source.Handle, IdPause);
        }

        _source.RemoveHook(WndProc);
        _source.Dispose();
    }

    private void TryRegister(int id, HotkeyChord chord, List<string> notes)
    {
        if (_source.Handle == IntPtr.Zero || !TryVirtualKey(chord.Key, out var vk))
        {
            notes.Add($"{chord} could not be registered. Use the tray menu.");
            return;
        }

        if (!RegisterHotKey(_source.Handle, id, Modifiers(chord), vk))
        {
            notes.Add($"{chord} is already in use, so that hotkey was not registered. The tray menu still works.");
            return;
        }

        if (id == IdRecord)
            _recordRegistered = true;
        else
            _pauseRegistered = true;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmHotkey)
            return IntPtr.Zero;

        handled = true;
        var id = wParam.ToInt32();
        if (id == IdRecord)
            _onHotkey(HotkeyKind.RecordStop);
        else if (id == IdPause)
            _onHotkey(HotkeyKind.PauseResume);
        return IntPtr.Zero;
    }

    private static uint Modifiers(HotkeyChord chord)
    {
        var mods = ModNoRepeat;
        if (chord.Ctrl)
            mods |= ModControl;
        if (chord.Shift)
            mods |= ModShift;
        if (chord.Alt)
            mods |= ModAlt;
        if (chord.Win)
            mods |= ModWin;
        return mods;
    }

    private static bool TryVirtualKey(string key, out uint vk)
    {
        vk = 0;
        if (key.Length == 1)
        {
            var c = key[0];
            if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
            {
                vk = c;
                return true;
            }

            return false;
        }

        if (key.Length >= 2
            && key[0] == 'F'
            && int.TryParse(key.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            && n is >= 1 and <= 24)
        {
            vk = (uint)(0x6F + n);
            return true;
        }

        return false;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
