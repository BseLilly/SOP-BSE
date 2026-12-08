using System.Globalization;
using System.Text;

namespace SopRecorder.Core.Session;

/// <summary>
/// Creates <c>session-&lt;uuid&gt;/</c>, appends <c>events.ndjson</c> as events happen,
/// saves caller-supplied screenshot bytes, and publishes <c>session.json</c> on stop.
/// </summary>
public sealed class SessionWriter : IAsyncDisposable
{
    public const string SessionFileName = "session.json";
    public const string EventLogFileName = "events.ndjson";
    public const string ShotsDirectoryName = "shots";

    private static readonly Encoding Utf8 = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _logPath;
    private FileStream? _stream;
    private int _nextIndex = 1;
    private int _nextShot = 1;
    private bool _stopped;

    private SessionWriter(string sessionDirectory, string shotsDirectory, Guid sessionId, FileStream stream)
    {
        SessionDirectory = sessionDirectory;
        ShotsDirectory = shotsDirectory;
        SessionId = sessionId;
        _logPath = Path.Combine(sessionDirectory, EventLogFileName);
        _stream = stream;
    }

    public string SessionDirectory { get; }

    public string ShotsDirectory { get; }

    public Guid SessionId { get; }

    public static string FolderName(Guid sessionId) => "session-" + sessionId.ToString("D");

    public static string ShotRelativePath(int number) =>
        ShotsDirectoryName + "/" + number.ToString("D4", CultureInfo.InvariantCulture) + ".png";

    public static async Task<SessionWriter> StartAsync(
        string sessionsRoot,
        Guid sessionId,
        string recorderVersion,
        DateTimeOffset startedAt,
        MachineInfo machine,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionsRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(recorderVersion);
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(machine.Monitors);
        if (machine.Os is null)
            throw new ArgumentException("Machine OS is required.", nameof(machine));

        var sessionDirectory = Path.Combine(sessionsRoot, FolderName(sessionId));
        var shotsDirectory = Path.Combine(sessionDirectory, ShotsDirectoryName);
        Directory.CreateDirectory(shotsDirectory);

        var stream = new FileStream(
            Path.Combine(sessionDirectory, EventLogFileName),
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.Read,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.WriteThrough);

        var writer = new SessionWriter(sessionDirectory, shotsDirectory, sessionId, stream);

        try
        {
            var header = new Session(
                Session.CurrentSchemaVersion,
                sessionId.ToString("D"),
                recorderVersion,
                startedAt,
                EndedAt: null,
                machine,
                Array.Empty<SessionEvent>());
            await writer.WriteLineAsync(SessionJson.Serialize(header), cancellationToken).ConfigureAwait(false);
            return writer;
        }
        catch
        {
            await writer.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    /// Appends one event. <paramref name="sessionEvent"/>'s index is replaced with the
    /// next 1-based index. A non-null <see cref="SessionEvent.Text"/> is rejected and
    /// nothing is written. A password element's name is cleared first
    /// (<see cref="PasswordNames.Clear"/>), whichever fallback produced it.
    /// </summary>
    public async Task<SessionEvent> AppendEventAsync(
        SessionEvent sessionEvent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sessionEvent);
        TypedText.RejectIfPresent(sessionEvent);
        ComboKeys.RejectIfInvalid(sessionEvent);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfClosed();
            var stored = PasswordNames.Clear(sessionEvent) with { Index = _nextIndex };
            var line = SessionJson.SerializeEvent(stored);
            try
            {
                await WriteLineAsync(line, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // A torn line has to stay the last line. Further appends would hide it from recovery.
                await SealAsync().ConfigureAwait(false);
                throw;
            }

            _nextIndex++;
            return stored;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Writes <paramref name="bytes"/> as the next <c>shots/0001.png</c> file.
    /// Bytes are stored as given: no capture, decode, or highlight drawing.
    /// </summary>
    public async Task<string> SaveScreenshotAsync(
        ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfClosed();
            var number = _nextShot;
            var relative = ShotRelativePath(number);
            var fullPath = Path.Combine(ShotsDirectory, number.ToString("D4", CultureInfo.InvariantCulture) + ".png");
            await using (var stream = new FileStream(
                fullPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }

            _nextShot++;
            return relative;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Writes <c>session.json</c> from the on-disk log. <paramref name="endedAt"/> is the stop time.
    /// </summary>
    public async Task<Session> StopAsync(DateTimeOffset endedAt, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ThrowIfClosed();
            if (_stream is not null)
            {
                await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                _stream.Flush(flushToDisk: true);
            }

            var session = SessionLog.Rebuild(await ReadLogAsync(cancellationToken).ConfigureAwait(false), endedAt);
            var json = SessionJson.Serialize(session) + "\n";
            await AtomicFile.WriteAllTextAsync(
                Path.Combine(SessionDirectory, SessionFileName),
                json,
                cancellationToken).ConfigureAwait(false);
            await SealAsync().ConfigureAwait(false);
            return session;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Rebuilds a missing <c>session.json</c> from <c>events.ndjson</c>.
    /// <c>endedAt</c> is <see cref="CrashRecoveryEndedAt.Value"/> (null): recovery does not invent an end time.
    /// A truncated last line is ignored.
    /// </summary>
    public static async Task<Session> RecoverAsync(
        string sessionDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionDirectory);
        var logPath = Path.Combine(sessionDirectory, EventLogFileName);
        var sessionPath = Path.Combine(sessionDirectory, SessionFileName);
        if (!File.Exists(logPath))
            throw new FileNotFoundException("No events.ndjson to recover.", logPath);
        if (File.Exists(sessionPath))
            throw new InvalidOperationException("session.json already exists; recovery only builds a missing session.json.");

        var ndjson = await File.ReadAllTextAsync(logPath, Utf8, cancellationToken).ConfigureAwait(false);
        var session = SessionLog.Rebuild(ndjson, CrashRecoveryEndedAt.Value);
        await AtomicFile.WriteAllTextAsync(sessionPath, SessionJson.Serialize(session) + "\n", cancellationToken)
            .ConfigureAwait(false);
        return session;
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await SealAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task WriteLineAsync(string line, CancellationToken cancellationToken)
    {
        if (line.Contains('\n') || line.Contains('\r'))
            throw new InvalidOperationException("An events.ndjson record must be one line.");

        var stream = _stream ?? throw new InvalidOperationException("Session is not open for writing.");
        var bytes = Utf8.GetBytes(line + "\n");
        await stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        stream.Flush(flushToDisk: true);
    }

    private async Task<string> ReadLogAsync(CancellationToken cancellationToken)
    {
        await using var read = new FileStream(
            _logPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite,
            bufferSize: 4096,
            FileOptions.Asynchronous | FileOptions.SequentialScan);
        using var reader = new StreamReader(read, Utf8);
        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }

    private void ThrowIfClosed()
    {
        if (_stopped || _stream is null)
            throw new InvalidOperationException("Session is not open for writing.");
    }

    private async Task SealAsync()
    {
        _stopped = true;
        if (_stream is null)
            return;

        var stream = _stream;
        _stream = null;
        await stream.DisposeAsync().ConfigureAwait(false);
    }
}
