using TgBotApiEmulator.Contracts;
using TgBotApiEmulator.Storage.Contracts.Entities;
using TgBotApiEmulator.Utilities;

namespace TgBotApiEmulator.Storage.Contracts;

internal interface ITgBotSessionStorage
{
    Task<IEnumerable<TgSession>> GetTgSessionsAsync(
        TgSessionId? tgSessionId,
        CancellationToken cancellationToken,
        string? nonUniqueName = null,
        string? botTokenHash = null,
        DateTimeOptionalInterval? dtmCreatedBetweenIncluding = null,
        DateTimeOptionalInterval? dtmLastUpdatedBetweenIncluding = null,
        SessionOrdering[]? orderBy = null,
        bool includeDeleted = false);

    Task<int> CountTgSessionsAsync(
        CancellationToken cancellationToken,
        string? botTokenHash = null,
        bool includeDeleted = false);

    /// <summary>
    /// Soft-deletes a session: marks it as deleted and not active. The record is kept
    /// in the database. If the session is the current one for its bot,
    /// <see cref="TgBotSettings.CurrentTgSessionId"/> is cleared for that bot so the session
    /// becomes inactive and a new session can be created later.
    /// Returns true if the session was found and deleted, false if not found.
    /// </summary>
    Task<bool> DeleteTgSessionAsync(
        TgSessionId sessionId,
        CancellationToken cancellationToken);

    TgSession GetTgSessionById(
        TgSessionId tgSessionId);

    TgSession CreateTgSession(
        string nonUniqueName,
        TgBotId tgBotId,
        TgBotSettingsId? tgBotSettingsId = null);

    /// <summary>
    /// Returns the <see cref="TgBotId"/> for the given bot token hash, creating the
    /// <see cref="TgBot"/> if it does not exist yet.
    /// </summary>
    TgBotId GetOrCreateTgBotId(string botTokenHash);

    Task<TgSession?> RenameTgSessionAsync(
        TgSessionId sessionId,
        string newName,
        CancellationToken cancellationToken);

    Task UpdateBotCredentialsAsync(
        TgSessionId sessionId,
        CancellationToken cancellationToken,
        string? botName = null,
        long? tgUserId = null);

    // Task<IEnumerable<TgSessionRecord>> GetOrderedRecordsAsync(
    //     CancellationToken cancellationToken,
    //     UpdateOffset? afterOffset = null);

    /// <summary>
    /// Returns updates ordered by their queue position (the record primary key).
    /// <paramref name="fromIncluding"/> is a queue position (record primary key), not a Telegram update ID.
    /// </summary>
    Task<IEnumerable<TgSessionUpdateRecord>> GetOrderedUpdatesAsync(
        TgSessionId sessionId,
        CancellationToken cancellationToken,
        TgSessionRecordId? fromIncluding = null,
        string? updateType = null,
        bool excludeProducedByBot = false);

    /// <summary>
    /// Finds the record primary key of the last update the bot received, based on the
    /// offset the bot passed to getUpdates. The offset may belong either to the Telegram
    /// update ID space (after recording proxy mode) or to the Emulator queue space.
    /// </summary>
    Task<TgSessionRecordId?> FindLastReceivedUpdateRecordIdAsync(
        TgSessionId sessionId,
        UpdateOffset botOffset,
        CancellationToken cancellationToken);

    Task<TgSessionRecord?> GetMostRecentRecordAsync(
        CancellationToken cancellationToken);

    Task RecordBotRequestAsync(
        TgSessionId tgSessionId,
        DateTime timestamp,
        string httpMethod,
        string tgBotApiMethod,
        string queryString,
        IReadOnlyDictionary<string, string> headers,
        string? body,
        CancellationToken cancellationToken);

    Task<TgSessionRecordId> RecordTgServerResponseAsync(
        TgSessionId tgSessionId,
        DateTime timestamp,
        string statusCode,
        string content,
        CancellationToken cancellationToken);

    /// <summary>
    /// Records an update. <paramref name="updateId"/> is the real Telegram update ID
    /// for updates received from Telegram servers, or null for updates produced locally.
    /// Locally produced updates are identified by the record primary key.
    /// </summary>
    Task<UpdateOffset> RecordUpdateAsync(
        TgSessionId tgSessionId,
        DateTime timestamp,
        string content,
        string updateType,
        UpdateOffset? updateId,
        TgSessionRecordId? parentId,
        bool isProducedByBot,
        CancellationToken cancellationToken);

    Task<TgSessionRecordId?> GetLastReceivedUpdateRecordIdAsync(
        TgSessionId tgSessionId,
        CancellationToken cancellationToken);

    Task SetLastReceivedUpdateRecordIdAsync(
        TgSessionId tgSessionId,
        TgSessionRecordId recordId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Starts a test run for the given bot token hash: creates a new session,
    /// blocks all other (non-deleted) sessions for that token so they cannot
    /// receive updates or be selected as active, and returns the new session.
    /// </summary>
    Task<TgSession> BeginTestRunAsync(
        string botTokenHash,
        CancellationToken cancellationToken);

    /// <summary>
    /// Ends a test run for the given bot token hash: unblocks all (non-deleted)
    /// sessions for that token. The test session remains the current session.
    /// </summary>
    Task EndTestRunAsync(
        string botTokenHash,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns true if a test run is currently active for the given bot token hash
    /// (i.e. only the current session may receive updates).
    /// </summary>
    Task<bool> IsTestRunInProgressAsync(
        string botTokenHash,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns all (non-deleted) sessions for the given bot token hash,
    /// regardless of whether they are the current session.
    /// </summary>
    Task<IEnumerable<TgSession>> GetSessionsByTokenAsync(
        string botTokenHash,
        CancellationToken cancellationToken);
}
