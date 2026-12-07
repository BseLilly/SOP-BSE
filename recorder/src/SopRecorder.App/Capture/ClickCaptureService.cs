using System.Threading.Channels;
using SopRecorder.Core.Capture;
using SopRecorder.Core.Session;

namespace SopRecorder.App;

/// <summary>
/// Hook plus the single worker. The hook is installed only while recording.
/// </summary>
internal sealed class ClickCaptureService : IDisposable
{
    private readonly Channel<RawMouseInput> _channel;
    private readonly LowLevelMouseHook _hook;
    private readonly Win32ClickContextProbe _probe;
    private readonly FlaUiElementLookup _lookup;
    private readonly ClickCaptureProcessor _processor;
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Task _worker;
    private int _inFlight;
    private int _disposed;

    public ClickCaptureService(RecordingSession session, Action<string> notify)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(notify);

        _channel = Channel.CreateUnbounded<RawMouseInput>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = true,
        });
        _hook = new LowLevelMouseHook(_channel.Writer);
        _probe = new Win32ClickContextProbe();
        _lookup = new FlaUiElementLookup();
        _processor = new ClickCaptureProcessor(
            () => session.Phase,
            _probe,
            new GdiScreenCapturer(),
            _lookup,
            session,
            notify,
            NativeDoubleClick.Read());
        _worker = Task.Factory.StartNew(
            () => WorkerAsync(_lifetime.Token),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap();
    }

    public bool InstallHook(IReadOnlyList<MonitorInfo> monitors)
    {
        _probe.UseSessionMonitors(monitors);
        return _hook.Install();
    }

    public void RemoveHook() => _hook.Uninstall();

    /// <summary>
    /// Unhooks, then waits until clicks already queued have been written.
    /// Call this before <see cref="RecordingSession.StopAsync"/> so the stop does not
    /// race the last click, and so nothing is captured after stop.
    /// </summary>
    public async Task DrainAsync()
    {
        RemoveHook();
        for (var i = 0; i < 120; i++)
        {
            if (Volatile.Read(ref _inFlight) == 0 && _channel.Reader.Count == 0)
                return;
            await Task.Delay(25).ConfigureAwait(false);
        }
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
            await foreach (var input in _channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                Interlocked.Increment(ref _inFlight);
                try
                {
                    await _processor.HandleAsync(input, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception)
                {
                    // One failed click must not uninstall the hook.
                }
                finally
                {
                    Interlocked.Decrement(ref _inFlight);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}
