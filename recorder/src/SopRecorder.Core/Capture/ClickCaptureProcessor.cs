using SopRecorder.Core.Config;
using SopRecorder.Core.Coordinates;
using SopRecorder.Core.Session;

namespace SopRecorder.Core.Capture;

/// <summary>
/// One consumer for mouse-downs. Takes the screenshot first, then the UIA lookup.
/// The hook callback never calls this.
/// </summary>
public sealed class ClickCaptureProcessor
{
    private readonly Func<SessionPhase> _phase;
    private readonly IClickContextProbe _probe;
    private readonly IWindowCapturer _capturer;
    private readonly IElementLookup _lookup;
    private readonly IClickEventStore _store;
    private readonly Action<string> _notify;
    private readonly DoubleClickClassifier _doubleClick;
    private readonly ScreenshotReuseState _reuse = new();
    private readonly ElevationNotices _elevation = new();
    private readonly TypingAggregator? _typing;
    private readonly ProcessBlocklist? _blocklist;
    private readonly BlockedAppSignal? _blocked;
    private readonly UiaCallGuard? _uiaGuard;

    public ClickCaptureProcessor(
        Func<SessionPhase> phase,
        IClickContextProbe probe,
        IWindowCapturer capturer,
        IElementLookup lookup,
        IClickEventStore store,
        Action<string> notify,
        DoubleClickPolicy? doubleClick = null,
        TypingAggregator? typing = null,
        ProcessBlocklist? blocklist = null,
        BlockedAppSignal? blocked = null,
        UiaCallGuard? uiaGuard = null)
    {
        _phase = phase ?? throw new ArgumentNullException(nameof(phase));
        _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        _capturer = capturer ?? throw new ArgumentNullException(nameof(capturer));
        _lookup = lookup ?? throw new ArgumentNullException(nameof(lookup));
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _notify = notify ?? throw new ArgumentNullException(nameof(notify));
        _doubleClick = new DoubleClickClassifier(doubleClick ?? DoubleClickPolicy.Default);
        _typing = typing;
        _blocklist = blocklist;
        _blocked = blocked;
        _uiaGuard = uiaGuard;
    }

    public async Task HandleAsync(RawMouseInput input, CancellationToken cancellationToken = default)
    {
        if (_phase() != SessionPhase.Recording)
            return;

        if (!MouseMessageMap.TryMap(input.Message, out var type, out var button))
            return;

        var context = _probe.Probe(input.X, input.Y, input.ForegroundHwnd);
        if (context.IsRecorderWindow)
        {
            await FlushTyping(input.TimeUtc, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (IsBlocked(context))
        {
            // The click ends the previous field. Nothing in the blocked app is captured.
            await FlushTyping(input.TimeUtc, cancellationToken).ConfigureAwait(false);
            _blocked?.Set(true);
            return;
        }

        _blocked?.Set(false);

        if (_phase() != SessionPhase.Recording)
            return;

        await FlushTyping(input.TimeUtc, cancellationToken).ConfigureAwait(false);

        var raw = new PixelPoint(input.X, input.Y);
        type = _doubleClick.Apply(type, button, raw, input.TimeUtc);

        if (!CapturePlanner.TryPlan(context, raw, out var plan))
        {
            await FinishAsync(input, type, button, context, raw, capture: null, png: null, reusePath: null, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        var reusing = _reuse.CanReuse(input.TimeUtc, context.RootHwnd);
        byte[]? png = null;
        if (!reusing)
        {
            if (_phase() != SessionPhase.Recording)
                return;

            png = Capture(plan.CaptureBounds);
        }

        if (_phase() != SessionPhase.Recording)
            return;

        var captureBounds = reusing ? _reuse.CaptureBounds : plan.CaptureBounds;
        if (!TryShotClick(plan, captureBounds, out var shotClick, out var storedPoint))
        {
            await FinishAsync(input, type, button, context, plan.Click, capture: null, png: null, reusePath: null, cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        ShotInfo? shot = null;
        ReadOnlyMemory<byte>? storedPng = null;
        string? reusePath = null;
        if (reusing && _reuse.RelativePath is not null)
        {
            shot = new ShotInfo(_reuse.RelativePath, shotClick, captureBounds);
            reusePath = _reuse.RelativePath;
        }
        else if (png is { Length: > 0 })
        {
            shot = new ShotInfo(string.Empty, shotClick, plan.CaptureBounds);
            storedPng = png;
        }

        await FinishAsync(input, type, button, context, storedPoint, shot, storedPng, reusePath, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task FinishAsync(
        RawMouseInput input,
        EventType type,
        string button,
        ClickCaptureContext context,
        PixelPoint screenPoint,
        ShotInfo? capture,
        ReadOnlyMemory<byte>? png,
        string? reusePath,
        CancellationToken cancellationToken)
    {
        if (_phase() != SessionPhase.Recording)
            return;

        var lookup = Lookup(input.X, input.Y, context, input.TimeUtc, cancellationToken);
        var (element, source) = ElementLabel.From(lookup.Element);
        var sessionEvent = new SessionEvent(
            Index: 0,
            T: input.TimeUtc,
            Type: type,
            Button: button,
            Screen: new ScreenPoint(screenPoint.X, screenPoint.Y, context.MonitorId),
            Window: new WindowInfo(
                context.WindowTitle ?? string.Empty,
                ProcessNames.ForEvent(context.ProcessName),
                context.WindowBounds),
            Element: element,
            LabelSource: source,
            Shot: capture,
            Text: null);

        var stored = await _store.CommitClickAsync(sessionEvent, png, cancellationToken).ConfigureAwait(false);
        if (stored is null)
            return;

        if (stored.Shot is { File: { Length: > 0 } file })
            _reuse.Note(input.TimeUtc, context.RootHwnd, file, stored.Shot.CaptureBounds);
        else if (reusePath is not null)
            _reuse.Note(input.TimeUtc, context.RootHwnd, reusePath, _reuse.CaptureBounds);

        var notice = _elevation.Next(context.ElevatedProcessId, context.ElevatedProcessId > 0);
        if (notice is null)
            return;

        try
        {
            _notify(notice);
        }
        catch (Exception)
        {
            // The click is already stored. A tray failure must not drop later clicks.
        }
    }

    private bool IsBlocked(ClickCaptureContext context)
    {
        if (_blocklist is null)
            return false;
        return _blocklist.Matches(context.ProcessName) || _blocklist.Matches(context.ForegroundProcessName);
    }

    private async Task FlushTyping(DateTimeOffset time, CancellationToken cancellationToken)
    {
        if (_typing is null || _phase() != SessionPhase.Recording)
            return;
        var sessionEvent = _typing.OnClick(time);
        if (sessionEvent is null)
            return;
        await _store.CommitClickAsync(sessionEvent, null, cancellationToken).ConfigureAwait(false);
    }

    private byte[]? Capture(Bounds bounds)
    {
        try
        {
            return _capturer.CapturePng(bounds);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private ElementLookupResult Lookup(
        int x,
        int y,
        ClickCaptureContext context,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        try
        {
            // A refused query is reported as a timeout: the click is kept with no element,
            // and a focus lookup that shares this rule does not split an open typing field.
            if (!UiaCallGuard.ShouldQuery(
                    _uiaGuard,
                    _lookup as IUiaFlight,
                    context.ProcessName,
                    context.WindowClasses,
                    context.HitHwnd,
                    now))
            {
                return ElementLookupResult.Timeout;
            }

            var result = _lookup.Lookup(x, y, ElementLookupLimits.Timeout, cancellationToken, context.ProcessName);
            _uiaGuard?.Note(context.ProcessName, context.HitHwnd, result, now);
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

    private static bool TryShotClick(
        CapturePlanner.CapturePlan plan,
        Bounds captureBounds,
        out PixelPoint shotClick,
        out PixelPoint storedPoint)
    {
        storedPoint = plan.Click;
        try
        {
            shotClick = ScreenshotCoordinates.ToScreenshotPixel(
                storedPoint,
                plan.CoordinateBounds,
                plan.Scale,
                captureBounds);
            return true;
        }
        catch (ArgumentOutOfRangeException)
        {
            if (!ClickPointClamp.TryClampInside(plan.Click, plan.CoordinateBounds, out storedPoint))
            {
                shotClick = default;
                return false;
            }

            try
            {
                shotClick = ScreenshotCoordinates.ToScreenshotPixel(
                    storedPoint,
                    plan.CoordinateBounds,
                    plan.Scale,
                    captureBounds);
                return true;
            }
            catch (ArgumentOutOfRangeException)
            {
                shotClick = default;
                return false;
            }
        }
    }
}
