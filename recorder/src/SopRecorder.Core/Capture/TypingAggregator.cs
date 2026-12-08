using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// Collapses typing in one field into a single <c>type</c> event.
/// The event has element and window info. <c>text</c> is always null.
/// There is no character count: SPEC §6 has no such field.
/// The aggregator never accepts characters, a virtual key, or a text argument.
/// </summary>
public sealed class TypingAggregator
{
    public static readonly TimeSpan IdleInterval = TimeSpan.FromSeconds(3);

    private OpenField? _open;

    public DateTimeOffset? IdleDueAt => _open is null ? null : _open.Last + IdleInterval;

    /// <summary>
    /// True when the open field is a password. Used so a shortcut in that field is not stored.
    /// </summary>
    public bool OpenFieldIsPassword => _open?.Snapshot.Element?.IsPassword == true;

    /// <summary>
    /// One opaque keystroke. A resolved focus that is a different field flushes the previous field.
    /// A timed-out lookup does not flush and does not replace a field already identified.
    /// </summary>
    public SessionEvent? NoteTyping(DateTimeOffset time, FocusSnapshot snapshot, bool focusResolved)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (_open is null)
        {
            _open = OpenField.Start(time, snapshot, focusResolved);
            return null;
        }

        if (!focusResolved)
        {
            _open.Touch(time);
            return null;
        }

        if (!_open.Resolved)
        {
            _open.Adopt(time, snapshot);
            return null;
        }

        if (_open.SameField(snapshot))
        {
            _open.Touch(time);
            return null;
        }

        var flushed = _open.ToEvent();
        _open = OpenField.Start(time, snapshot, resolved: true);
        return flushed;
    }

    public SessionEvent? OnClick(DateTimeOffset time) => Flush();

    public SessionEvent? OnEnterOrTab(DateTimeOffset time) => Flush();

    public SessionEvent? OnPauseOrStop(DateTimeOffset time) => Flush();

    public SessionEvent? FlushIfIdle(DateTimeOffset now)
    {
        if (_open is null || now < _open.Last + IdleInterval)
            return null;
        return Flush();
    }

    /// <summary>
    /// Foreground process changed, so the open field is no longer focused.
    /// An empty process name is ignored (a failed lookup must not split the field).
    /// </summary>
    public SessionEvent? FlushIfWindowChanged(DateTimeOffset time, string? process)
    {
        if (_open is null || string.IsNullOrEmpty(process))
            return null;

        var current = _open.Process;
        if (string.IsNullOrEmpty(current) || string.Equals(current, process, StringComparison.OrdinalIgnoreCase))
            return null;
        return Flush();
    }

    private SessionEvent? Flush()
    {
        if (_open is null)
            return null;
        var flushed = _open.ToEvent();
        _open = null;
        return flushed;
    }

    private sealed class OpenField
    {
        private OpenField(DateTimeOffset started, FocusSnapshot snapshot, bool resolved)
        {
            Started = started;
            Last = started;
            Snapshot = snapshot;
            Resolved = resolved;
        }

        public DateTimeOffset Started { get; }

        public DateTimeOffset Last { get; private set; }

        public FocusSnapshot Snapshot { get; private set; }

        public bool Resolved { get; private set; }

        public string Process => Snapshot.Window.Process;

        public static OpenField Start(DateTimeOffset time, FocusSnapshot snapshot, bool resolved) =>
            new(time, snapshot, resolved);

        public void Touch(DateTimeOffset time) => Last = time;

        public void Adopt(DateTimeOffset time, FocusSnapshot snapshot)
        {
            Snapshot = snapshot;
            Resolved = true;
            Last = time;
        }

        public bool SameField(FocusSnapshot snapshot) => Snapshot.SameField(snapshot);

        public SessionEvent ToEvent()
        {
            var sessionEvent = new SessionEvent(
                Index: 0,
                T: Started,
                Type: EventType.Type,
                Button: null,
                Screen: null,
                Window: Snapshot.Window,
                Element: Snapshot.Element,
                LabelSource: Snapshot.LabelSource,
                Shot: null,
                Text: null);
            return PasswordNames.Clear(sessionEvent);
        }
    }
}
