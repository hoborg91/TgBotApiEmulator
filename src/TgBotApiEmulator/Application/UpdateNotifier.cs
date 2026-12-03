using System.Collections.Concurrent;
using TgBotApiEmulator.Contracts;

namespace TgBotApiEmulator.Application;

/// <summary>
/// Per-session, level-triggered change signal. Each session owns a single notification task
/// that is completed and replaced on every <see cref="Notify"/>. There is no waiter list, so
/// waiters cannot leak and repeated notifications are coalesced into one version bump.
/// </summary>
internal sealed class UpdateNotifier : IUpdateNotifier
{
    private readonly ConcurrentDictionary<TgSessionId, Signal> _signals = new();

    public long GetVersion(TgSessionId sessionId) => GetSignal(sessionId).Version;

    public async Task WaitForChangeAsync(
        TgSessionId sessionId,
        long observedVersion,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        if (timeout <= TimeSpan.Zero)
        {
            return;
        }

        var signal = GetSignal(sessionId);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        while (true)
        {
            // Read the notification task before the version: if Notify runs in between,
            // either the version has already changed or the captured task is completed,
            // so the change cannot be missed.
            var notification = signal.Task;

            if (signal.Version != observedVersion)
            {
                return;
            }

            try
            {
                await notification.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // The timeout elapsed before the signal changed.
                return;
            }

            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    public void Notify(TgSessionId sessionId) => GetSignal(sessionId).Pulse();

    /// <summary>
    /// Number of sessions tracked by the notifier. Used by tests to verify that repeated
    /// waits do not accumulate state.
    /// </summary>
    internal int TrackedSessionCount => _signals.Count;

    private Signal GetSignal(TgSessionId sessionId) =>
        _signals.GetOrAdd(sessionId, static _ => new Signal());

    private sealed class Signal
    {
        private TaskCompletionSource _notification = CreateNotification();
        private long _version;

        public long Version => Volatile.Read(ref _version);

        public Task Task => Volatile.Read(ref _notification).Task;

        public void Pulse()
        {
            Interlocked.Increment(ref _version);

            while (true)
            {
                var current = Volatile.Read(ref _notification);
                var next = CreateNotification();

                if (Interlocked.CompareExchange(ref _notification, next, current) == current)
                {
                    current.TrySetResult();
                    return;
                }
            }
        }

        private static TaskCompletionSource CreateNotification() =>
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
