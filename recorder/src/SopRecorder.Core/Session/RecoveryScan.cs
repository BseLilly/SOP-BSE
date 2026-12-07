namespace SopRecorder.Core.Session;

/// <summary>
/// Picks session folders that still need <see cref="SessionWriter.RecoverAsync"/>.
/// A folder that already has <c>session.json</c> is skipped, and that skip is not an error.
/// Only direct children of the sessions root are considered.
/// </summary>
public static class RecoveryScan
{
    public static bool NeedsRecovery(string sessionDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sessionDirectory);
        var hasLog = File.Exists(Path.Combine(sessionDirectory, SessionWriter.EventLogFileName));
        var hasSession = File.Exists(Path.Combine(sessionDirectory, SessionWriter.SessionFileName));
        return hasLog && !hasSession;
    }

    public static IReadOnlyList<string> FoldersNeedingRecovery(string sessionsRoot)
    {
        if (string.IsNullOrWhiteSpace(sessionsRoot) || !Directory.Exists(sessionsRoot))
            return Array.Empty<string>();

        var found = new List<string>();
        foreach (var directory in Directory.EnumerateDirectories(sessionsRoot).OrderBy(path => path, StringComparer.Ordinal))
        {
            if (NeedsRecovery(directory))
                found.Add(directory);
        }

        return found;
    }

    /// <summary>
    /// Recovers every folder from <see cref="FoldersNeedingRecovery"/>.
    /// A failure is returned, not thrown, so startup can show a notice and keep going.
    /// <see cref="OperationCanceledException"/> still propagates.
    /// </summary>
    public static async Task<IReadOnlyList<RecoveryFailure>> RecoverPendingAsync(
        string sessionsRoot,
        CancellationToken cancellationToken = default)
    {
        var failures = new List<RecoveryFailure>();
        foreach (var directory in FoldersNeedingRecovery(sessionsRoot))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await SessionWriter.RecoverAsync(directory, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failures.Add(new RecoveryFailure(directory, ex.Message));
            }
        }

        return failures;
    }
}
