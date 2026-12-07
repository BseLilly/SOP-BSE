namespace SopRecorder.Core.Session;

/// <summary>
/// Idle / Recording / Paused for one tray process.
/// Record and Stop call <see cref="SessionWriter"/>. Pause and Resume change
/// <see cref="Phase"/> only: they do not write a pause marker or any other log line.
/// </summary>
public sealed class RecordingSession : IClickEventStore, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private SessionWriter? _writer;
    private int _disposed;
    private int _phase = (int)SessionPhase.Idle;

    /// <summary>
    /// Written under <see cref="_gate"/> and read from the click worker.
    /// The read is atomic so the worker can skip work while paused without taking the gate.
    /// </summary>
    public SessionPhase Phase
    {
        get => (SessionPhase)Volatile.Read(ref _phase);
        private set => Volatile.Write(ref _phase, (int)value);
    }

    public string? SessionDirectory => _writer?.SessionDirectory;

    public async Task RecordAsync(
        string sessionsRoot,
        Guid sessionId,
        string recorderVersion,
        DateTimeOffset startedAt,
        MachineInfo machine,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var next = SessionStateMachine.Transition(Phase, SessionCommand.Record);
            _writer = await SessionWriter.StartAsync(
                sessionsRoot,
                sessionId,
                recorderVersion,
                startedAt,
                machine,
                cancellationToken).ConfigureAwait(false);
            Phase = next;
        }
        finally
        {
            _gate.Release();
        }
    }

    public Task PauseAsync(CancellationToken cancellationToken = default) =>
        ChangePhaseAsync(SessionCommand.Pause, cancellationToken);

    public Task ResumeAsync(CancellationToken cancellationToken = default) =>
        ChangePhaseAsync(SessionCommand.Resume, cancellationToken);

    /// <summary>
    /// Appends a click and, when <paramref name="newScreenshotPng"/> is present, saves it.
    /// Pause and idle write nothing: no event line and no screenshot file.
    /// </summary>
    public async Task<SessionEvent?> CommitClickAsync(
        SessionEvent sessionEvent,
        ReadOnlyMemory<byte>? newScreenshotPng,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionEvent);
        TypedText.RejectIfPresent(sessionEvent);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (Phase != SessionPhase.Recording || _writer is null)
                return null;

            var toStore = sessionEvent;
            if (newScreenshotPng is { Length: > 0 } png && toStore.Shot is not null)
            {
                var relative = await _writer.SaveScreenshotAsync(png, cancellationToken).ConfigureAwait(false);
                toStore = toStore with { Shot = toStore.Shot with { File = relative } };
            }

            return await _writer.AppendEventAsync(toStore, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<Session> StopAsync(DateTimeOffset endedAt, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var next = SessionStateMachine.Transition(Phase, SessionCommand.Stop);
            var writer = _writer ?? throw new InvalidOperationException("Recording has no open session.");
            var session = await writer.StopAsync(endedAt, cancellationToken).ConfigureAwait(false);
            _writer = null;
            Phase = next;
            await writer.DisposeAsync().ConfigureAwait(false);
            return session;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
            return;

        try
        {
            if (Phase != SessionPhase.Idle)
                await StopAsync(DateTimeOffset.UtcNow).ConfigureAwait(false);
        }
        finally
        {
            _gate.Dispose();
        }
    }

    private async Task ChangePhaseAsync(SessionCommand command, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // Pause and resume must not touch the writer or the log.
            Phase = SessionStateMachine.Transition(Phase, command);
        }
        finally
        {
            _gate.Release();
        }
    }
}
