using System.Threading.Channels;
using SopRecorder.Core.Capture;
using SopRecorder.Core.Config;
using SopRecorder.Core.Session;

namespace SopRecorder.App;

/// <summary>
/// Mouse and keyboard hooks plus the single worker. Both hooks are installed and removed together.
/// The worker keeps click, typing, and badge updates in order.
/// </summary>
internal sealed class ClickCaptureService : IDisposable
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    private readonly Func<SessionPhase> _phase;
    private readonly Channel<RawInput> _channel;
    private readonly LowLevelInputHook _hook;
    private readonly Win32ClickContextProbe _probe;
    private readonly FlaUiElementLookup _lookup;
    private readonly ClickCaptureProcessor _clicks;
    private readonly KeyboardCaptureProcessor _keys;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Task _worker;
    private TaskCompletionSource<bool>? _flushDone;
    private int _inFlight;
    private int _disposed;

    public ClickCaptureService(
        RecordingSession session,
        Action<string> notify,
        ProcessBlocklist blocklist,
        HotkeyChord recordHotkey,
        HotkeyChord pauseHotkey,
        Action<bool> blockedChanged)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(notify);
        ArgumentNullException.ThrowIfNull(blocklist);
        ArgumentNullException.ThrowIfNull(recordHotkey);
        ArgumentNullException.ThrowIfNull(pauseHotkey);
        ArgumentNullException.ThrowIfNull(blockedChanged);

        _phase = () => session.Phase;
        _channel = Channel.CreateUnbounded<RawInput>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
        });
        _hook = new LowLevelInputHook(_channel.Writer, recordHotkey, pauseHotkey);
        _probe = new Win32ClickContextProbe();
        _lookup = new FlaUiElementLookup();
        var typing = new TypingAggregator();
        var blocked = new BlockedAppSignal(blockedChanged);
        var uiaGuard = new UiaCallGuard();
        _clicks = new ClickCaptureProcessor(
            _phase,
            _probe,
            new GdiScreenCapturer(),
            _lookup,
            session,
            notify,
            NativeDoubleClick.Read(),
            typing,
            blocklist,
            blocked,
            uiaGuard);
        _keys = new KeyboardCaptureProcessor(
            _phase,
            _probe,
            _lookup,
            session,
            typing,
            blocklist,
            blocked,
            uiaGuard);
        _worker = Task.Factory.StartNew(
            () => WorkerAsync(_lifetime.Token),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap();
    }

    public bool InstallHook(IReadOnlyList<MonitorInfo> monitors)
    {
        _probe.UseSessionMonitors(monitors);
        var installed = _hook.Install();
        _channel.Writer.TryWrite(RawInput.ForegroundPoll(DateTimeOffset.UtcNow));
        return installed;
    }

    public void RemoveHook() => _hook.Uninstall();

    /// <summary>
    /// Unhooks, flushes an open typing field, then waits until queued input has been written.
    /// Call this before pause or stop so the flush still sees <see cref="SessionPhase.Recording"/>.
    /// </summary>
    public async Task DrainAsync()
    {
        RemoveHook();
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Volatile.Write(ref _flushDone, done);
        if (!_channel.Writer.TryWrite(RawInput.SessionFlush(DateTimeOffset.UtcNow)))
            return;

        // The flush item is behind anything already queued, so completing it means those
        // events were written too. Pause and stop call this while the phase is still Recording.
        await Task.WhenAny(done.Task, Task.Delay(TimeSpan.FromSeconds(3))).ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _hook.Uninstall();
        _channel.Writer.TryComplete();
        _lifetime.Cancel();
        try
        {
            _worker.Wait(TimeSpan.FromSeconds(2));
        }
        catch (Exception)
        {
        }

        _lookup.Dispose();
        _lifetime.Dispose();
    }

    private async Task WorkerAsync(CancellationToken cancellationToken)
    {
        try
        {
            // One outstanding wait. A second WaitToReadAsync would race the first.
            var pending = _channel.Reader.WaitToReadAsync(cancellationToken).AsTask();
            while (!cancellationToken.IsCancellationRequested)
            {
                if (_phase() != SessionPhase.Recording)
                {
                    if (!await pending.ConfigureAwait(false))
                        break;
                    await DrainQueue(cancellationToken).ConfigureAwait(false);
                    pending = _channel.Reader.WaitToReadAsync(cancellationToken).AsTask();
                    continue;
                }

                // 250 ms is the badge poll and the idle check. Typing's 3 s idle is measured
                // on the aggregator; this loop only notices it on the next wake.
                var delay = Task.Delay(PollInterval);
                var done = await Task.WhenAny(pending, delay).ConfigureAwait(false);
                if (done == delay)
                {
                    await RunSideWork(cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (!await pending.ConfigureAwait(false))
                    break;
                await DrainQueue(cancellationToken).ConfigureAwait(false);
                pending = _channel.Reader.WaitToReadAsync(cancellationToken).AsTask();
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task RunSideWork(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _inFlight);
        try
        {
            if (_phase() != SessionPhase.Recording)
                return;
            await _keys.PollAsync(cancellationToken).ConfigureAwait(false);
            await _keys.FlushIdleAsync(DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
        }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }

    private async Task DrainQueue(CancellationToken cancellationToken)
    {
        while (_channel.Reader.TryRead(out var input))
        {
            Interlocked.Increment(ref _inFlight);
            try
            {
                if (input.Kind == RawInputKind.Mouse)
                    await _clicks.HandleAsync(input.AsMouse(), cancellationToken).ConfigureAwait(false);
                else
                    await _keys.HandleAsync(input, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // One failed event must not uninstall the hooks.
            }
            finally
            {
                if (input.Kind == RawInputKind.Flush)
                    Volatile.Read(ref _flushDone)?.TrySetResult(true);
                Interlocked.Decrement(ref _inFlight);
            }
        }
    }
}
