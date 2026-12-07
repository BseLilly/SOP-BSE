namespace SopRecorder.Core.Session;

/// <summary>
/// Idle / Recording / Paused for one tray process.
/// Record and Stop call <see cref="SessionWriter"/>. Pause and Resume change
/// <see cref="Phase"/> only: they do not write a pause marker or any other log line.
/// </summary>
public sealed class RecordingSession : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private SessionWriter? _writer;
    private int _disposed;

    public SessionPhase Phase { get; private set; } = SessionPhase.Idle;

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
