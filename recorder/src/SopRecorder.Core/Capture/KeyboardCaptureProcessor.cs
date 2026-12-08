using SopRecorder.Core.Config;
using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// Worker-side keyboard path. Typing becomes one <c>type</c> event per field.
/// A combo becomes a <c>keyCombo</c> event whose <c>keys</c> string is the shortcut.
/// <c>text</c> stays null. Enter and Tab flush typing and are also stored as key combos.
/// Nothing is written for a blocklisted app, and no key combo is written in a password field.
/// </summary>
public sealed class KeyboardCaptureProcessor
{
    private readonly Func<SessionPhase> _phase;
    private readonly IForegroundProbe _foreground;
    private readonly IFocusLookup _focus;
    private readonly IClickEventStore _store;
    private readonly TypingAggregator _typing;
    private readonly ProcessBlocklist _blocklist;
    private readonly BlockedAppSignal _blocked;
    private readonly UiaCallGuard? _uiaGuard;

    public KeyboardCaptureProcessor(
        Func<SessionPhase> phase,
        IForegroundProbe foreground,
        IFocusLookup focus,
        IClickEventStore store,
        TypingAggregator typing,
        ProcessBlocklist blocklist,
        BlockedAppSignal blocked,
        UiaCallGuard? uiaGuard = null)
    {
        _phase = phase ?? throw new ArgumentNullException(nameof(phase));
        _foreground = foreground ?? throw new ArgumentNullException(nameof(foreground));
        _focus = focus ?? throw new ArgumentNullException(nameof(focus));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _typing = typing ?? throw new ArgumentNullException(nameof(typing));
        _blocklist = blocklist ?? throw new ArgumentNullException(nameof(blocklist));
        _blocked = blocked ?? throw new ArgumentNullException(nameof(blocked));
        _uiaGuard = uiaGuard;
    }

    public async Task HandleAsync(RawInput input, CancellationToken cancellationToken = default)
    {
        if (_phase() != SessionPhase.Recording)
            return;

        switch (input.Kind)
        {
            case RawInputKind.Flush:
                await Commit(_typing.OnPauseOrStop(input.TimeUtc), cancellationToken).ConfigureAwait(false);
                return;
            case RawInputKind.Poll:
                await HandleForeground(_foreground.Probe(0), input.TimeUtc, cancellationToken).ConfigureAwait(false);
                return;
            case RawInputKind.Typing:
            case RawInputKind.Combo:
                await HandleKey(input, cancellationToken).ConfigureAwait(false);
                return;
        }
    }

    public Task PollAsync(CancellationToken cancellationToken = default) =>
        HandleAsync(RawInput.ForegroundPoll(DateTimeOffset.UtcNow), cancellationToken);

    public async Task FlushIdleAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (_phase() != SessionPhase.Recording)
            return;
        await Commit(_typing.FlushIfIdle(now), cancellationToken).ConfigureAwait(false);
    }

    private async Task HandleKey(RawInput input, CancellationToken cancellationToken)
    {
        var foreground = _foreground.Probe(input.ForegroundHwnd);
        if (foreground.IsRecorderWindow)
        {
            await Commit(_typing.OnClick(input.TimeUtc), cancellationToken).ConfigureAwait(false);
            _blocked.Set(false);
            return;
        }

        if (_blocklist.Matches(foreground.ProcessName))
        {
            // The previous field ended. Keys in the blocked app are not aggregated and not looked up.
            await Commit(_typing.OnClick(input.TimeUtc), cancellationToken).ConfigureAwait(false);
            _blocked.Set(true);
            return;
        }

        _blocked.Set(false);
        if (input.Kind == RawInputKind.Combo)
        {
            await WriteComboAsync(input, foreground, cancellationToken).ConfigureAwait(false);
            return;
        }

        var lookup = Lookup(foreground, input.TimeUtc, cancellationToken);
        var focusResolved = !lookup.TimedOut;
        var (element, source) = ElementLabel.From(lookup.Element);
        var snapshot = new FocusSnapshot(
            lookup.Element?.FieldKey,
            element,
            source,
            new WindowInfo(
                foreground.WindowTitle ?? string.Empty,
                ProcessNames.ForEvent(foreground.ProcessName),
                foreground.WindowBounds));
        var flushed = _typing.NoteTyping(input.TimeUtc, snapshot, focusResolved);
        await Commit(flushed, cancellationToken).ConfigureAwait(false);
    }

    private async Task HandleForeground(ForegroundTarget foreground, DateTimeOffset time, CancellationToken cancellationToken)
    {
        if (_phase() != SessionPhase.Recording)
            return;

        if (foreground.IsRecorderWindow)
        {
            await Commit(_typing.OnClick(time), cancellationToken).ConfigureAwait(false);
            _blocked.Set(false);
            return;
        }

        if (_blocklist.Matches(foreground.ProcessName))
        {
            await Commit(_typing.OnClick(time), cancellationToken).ConfigureAwait(false);
            _blocked.Set(true);
            return;
        }

        _blocked.Set(false);
        await Commit(
            _typing.FlushIfWindowChanged(time, ProcessNames.ForEvent(foreground.ProcessName)),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task WriteComboAsync(RawInput input, ForegroundTarget foreground, CancellationToken cancellationToken)
    {
        var password = _typing.OpenFieldIsPassword;
        ElementInfo? element = null;
        var source = LabelSource.None;
        if (!password)
        {
            var lookup = Lookup(foreground, input.TimeUtc, cancellationToken);
            (element, source) = ElementLabel.From(lookup.Element);
            if (element?.IsPassword == true)
                password = true;
        }

        if (input.FlushesTyping)
            await Commit(_typing.OnEnterOrTab(input.TimeUtc), cancellationToken).ConfigureAwait(false);

        if (password || !ComboKeys.IsValid(input.Keys))
            return;

        var sessionEvent = new SessionEvent(
            Index: 0,
            T: input.TimeUtc,
            Type: EventType.KeyCombo,
            Button: null,
            Screen: null,
            Window: new WindowInfo(
                foreground.WindowTitle ?? string.Empty,
                ProcessNames.ForEvent(foreground.ProcessName),
                foreground.WindowBounds),
            Element: element,
            LabelSource: source,
            Shot: null,
            Text: null,
            Keys: input.Keys);
        await Commit(sessionEvent, cancellationToken).ConfigureAwait(false);
    }

    private async Task Commit(SessionEvent? sessionEvent, CancellationToken cancellationToken)
    {
        if (sessionEvent is null || _phase() != SessionPhase.Recording)
            return;
        await _store.CommitClickAsync(sessionEvent, null, cancellationToken).ConfigureAwait(false);
    }

    private ElementLookupResult Lookup(ForegroundTarget foreground, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            // Timeout, not a resolved empty element: skipping the CefSharp view must not split typing.
            if (!UiaCallGuard.ShouldQuery(
                    _uiaGuard,
                    _focus as IUiaFlight,
                    foreground.ProcessName,
                    foreground.WindowClasses,
                    foreground.FocusHwnd,
                    now))
            {
                return ElementLookupResult.Timeout;
            }

            var result = _focus.LookupFocused(ElementLookupLimits.Timeout, cancellationToken, foreground.ProcessName);
            _uiaGuard?.Note(foreground.ProcessName, foreground.FocusHwnd, result, now);
            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return ElementLookupResult.Missing;
        }
    }
}
