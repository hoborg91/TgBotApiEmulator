using TgBotApiEmulator.Contracts;

namespace TgBotApiEmulator.Application;

/// <summary>
/// In-process, per-session change signal used to wake long-polling update readers
/// without querying the database. Notifications are level-triggered through a version
/// counter, so a notification raised before a waiter starts waiting is not lost.
/// </summary>
public interface IUpdateNotifier
{
    /// <summary>
    /// Returns the current version of the session signal. The version increases on every
    /// notification. Capture it before reading the database to avoid missing a concurrent update.
    /// </summary>
    long GetVersion(TgSessionId sessionId);

    /// <summary>
    /// Completes when the session signal version differs from <paramref name="observedVersion"/>,
    /// when <paramref name="timeout"/> elapses, or when <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    Task WaitForChangeAsync(
        TgSessionId sessionId,
        long observedVersion,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Signals that an update for the session has been persisted. Must be called only after
    /// the update is visible to readers.
    /// </summary>
    void Notify(TgSessionId sessionId);
}
