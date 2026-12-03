# TSK-27 Fix update notification (in progress)

Repair the broken synchronization between update recording and `UpdateReader.WaitForUpdateAsync`.
The current implementation looks event-driven but is effectively a 100 ms database poller that
leaks memory. This task replaces it with a correct per-session change signal and wires `Notify`
into the single recording choke point.

**This addresses DBT-3 complaints:**
- "it is increasingly expensive (meaning computational resources) to frequently query the database during `UpdateReader.WaitForUpdateAsync` method call because this strategy spawns plenty of queries, and the most of them return nothing"

## Findings

1. **`Notify` is never called in production.** It is referenced only by
   `UpdateNotifierIntegrationTests`. `BotController`, `EmulatorController` and
   `RecordingProxyFacade.RecordUpdateAsync` never notify, although TSK-9 is marked done.
   Therefore every wait ends via `CancellationTokenSource.CancelAfter` and the reader still
   polls the database every 100 ms.
2. **Unbounded waiter leak.** `UpdateNotifier.SubscribeAsync` appends a `TaskCompletionSource`
   to `_waiters[sessionId]` on every loop iteration. Cancellation only cancels the TCS; it never
   removes it, and `Notify` (the only remover) never runs. A single 30 s long poll leaks about
   300 TCSs and 300 undisposed cancellation registrations, and the list grows forever.
3. **Waiter list races.** `ConcurrentDictionary.TryAdd` silently drops a waiter when two callers
   subscribe concurrently for a session without waiters. `Notify` iterates the list after
   `TryRemove` without the lock while `SubscribeAsync` may still append to the same `List<T>`.
4. **Lost wakeups.** A `Notify` between the database query and `SubscribeAsync` is discarded
   because the notifier keeps no state, so wakeups are unreliable even after wiring.
5. **Inline continuations.** The TCS is created without
   `TaskCreationOptions.RunContinuationsAsynchronously`, so reader continuations run on the
   notifying thread.
6. **Duplicate broadcast ownership.** `RecordingProxyFacade.RecordUpdateAsync` already broadcasts
   to SignalR, and `UpdateNotifier.Notify` broadcasts again. Wiring `Notify` as-is would send two
   `NewUpdate` events per update.
7. **Reader timing defects.** The returned `Elapsed` is measured before the final wait and
   therefore under-reports waiting time. A zero timeout still sleeps one step, so every
   non-long-polling `getUpdates` pays at least 100 ms.

## Design

- `IUpdateNotifier` becomes a level-triggered, per-session change signal:
  - `long GetVersion(sessionId)` returns a monotonically increasing version.
  - `Task WaitForChangeAsync(sessionId, observedVersion, timeout, cancellationToken)` completes
    when the version differs from `observedVersion`, when the timeout elapses, or when cancelled.
  - `void Notify(sessionId)` increments the version and completes the current notification task,
    coalescing repeated notifications.
- The signal stores one `TaskCompletionSource` per session and swaps it on every `Notify`.
  There is no waiter list, no per-iteration allocation and nothing to clean up.
- `UpdateReader` captures the version **before** reading the database, so an update recorded
  concurrently cannot slip between the read and the wait (no lost wakeup).
- With a notifier present the reader waits the full remaining timeout instead of capping the wait
  at 100 ms. The 100 ms step remains only for the null-notifier path used by `UpdateReaderTests`
  that drives timing through `IClock`.
- `RecordingProxyFacade.RecordUpdateAsync` calls `Notify` after `SaveChangesAsync` returns. This
  is the single recording choke point: it covers `EmulatorController`, `BotController.sendMessage`
  and `BotController.setMessageReaction`, and recording-proxy `getUpdates` responses.
- `UpdateNotifier` no longer depends on `IUpdateBroadcaster`; SignalR broadcasting stays in
  `RecordingProxyFacade.RecordUpdateAsync` where the update is persisted. One owner per concern.
- `UpdateReader` gains a zero-timeout fast path (query once, return) and reports `Elapsed` after
  the wait, not before it.

## Acceptance criteria

- `Notify` is called for every recorded update from `RecordingProxyFacade.RecordUpdateAsync`.
- A waiting `WaitForUpdateAsync` returns promptly after the update is recorded, without polling.
- No update notification is lost when it is raised between the database read and the wait.
- Per-session isolation: a waiter is not woken by another session's update.
- Repeated waits and timeouts do not accumulate per-session state.
- A zero timeout returns immediately after a single database query.
- Existing `UpdateReaderTests` pass unchanged; `UpdateNotifierIntegrationTests` cover the new API.
- `dotnet build` and `dotnet test` succeed.

## Affected files

- `src/TgBotApiEmulator/Application/IUpdateNotifier.cs`
- `src/TgBotApiEmulator/Application/UpdateNotifier.cs`
- `src/TgBotApiEmulator/Application/UpdateReader.cs`
- `src/TgBotApiEmulator/Application/RecordingProxyFacade.cs`
- `src/TgBotApiEmulator.Tests/UpdateNotifierIntegrationTests.cs`
- `src/TgBotApiEmulator.Tests/UpdateNotifierTests.cs` (new)
- `src/TgBotApiEmulator.Tests/UpdateReaderTests.cs`
- `src/TgBotApiEmulator.Tests/BotControllerGetUpdatesTests.cs` (constructor alignment)

## Relationship to existing documents

- DBT-3 is marked paid off, but the notification path was never connected; this task completes it.
- TSK-8 delivered the notifier API; its implementation is replaced here.
- TSK-9 acceptance criteria were not implemented; the wiring is added here at the facade level.
- TSK-23 required `Notify` to trigger the SignalR broadcast. That responsibility stays in
  `RecordUpdateAsync`, which already broadcasts, to avoid a duplicate event per update.

## References

- docs/debt/DBT-3 DB polling should be replaced by synchronization (Paied off).md
- docs/tasks/TSK-8-update-notifier-service.md
- docs/tasks/TSK-9-wire-notifier-into-recording-points.md
- docs/tasks/TSK-23-wire-update-notifier-to-signalr-broadcast.md
