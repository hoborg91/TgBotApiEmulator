using System.Linq;
using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using TgBotApiEmulator.Contracts;
using TgBotApiEmulator.Storage.Contracts;
using TgBotApiEmulator.Storage.Contracts.Entities;
using TgBotApiEmulator.Utilities;

namespace TgBotApiEmulator.Storage;

internal sealed class TgBotSessionStorage(
    TgBotSessionContext dbContext,
    TimeProvider timeProvider,
    TgBotApiEmulator.Application.IRetranslatedRequestManager abortManager) : ITgBotSessionStorage, ISettingsStorage
{
    public TgSessionId? FindCurrentTgSessionAsync(
        string botTokenHash) => GetActiveSettings(GetOrCreateTgBotId(botTokenHash))?.CurrentTgSessionId;

    public async Task<TgSessionId> SetCurrentTgSessionAsync(
        string botTokenHash,
        TgSessionId tgSessionId,
        CancellationToken cancellationToken)
    {
        var tgBotId = GetOrCreateTgBotId(botTokenHash);
        var oldSettings = GetActiveSettings(tgBotId);

        await ActivateSuccessorAsync(
            tgBotId,
            oldSettings,
            TgBotSettings.CreateSuccessor(
                oldSettings,
                tgBotId,
                currentTgSessionId: tgSessionId,
                dtmCreated: DateTime.UtcNow,
                isActive: true),
            cancellationToken);

        return tgSessionId;
    }

    public async Task<OperatingMode?> FindOperatingModeAsync(
        string botTokenHash,
        CancellationToken cancellationToken)
    {
        var tgBotId = GetOrCreateTgBotId(botTokenHash);
        var settings = GetActiveSettings(tgBotId);
        return settings?.OperatingMode;
    }

    public async Task SetOperatingModeAsync(
        string botTokenHash,
        OperatingMode operatingMode,
        CancellationToken cancellationToken)
    {
        var tgBotId = GetOrCreateTgBotId(botTokenHash);
        var oldSettings = GetActiveSettings(tgBotId);

        await ActivateSuccessorAsync(
            tgBotId,
            oldSettings,
            TgBotSettings.CreateSuccessor(
                oldSettings,
                tgBotId,
                dtmCreated: DateTime.UtcNow,
                isActive: true,
                operatingMode: operatingMode),
            cancellationToken);
    }

    public async Task<TgBotSettings> ActivateSuccessorAsync(
        TgBotId tgBotId,
        TgBotSettings? previous,
        TgBotSettings successor,
        CancellationToken cancellationToken)
    {
        if (previous != null)
        {
            await (dbContext.TgBotSettings
                ?? throw new Exception())
                .Where(s => s.TgBotId == tgBotId && s.IsActive)
                .ExecuteUpdateAsync(s => s.SetProperty(s => s.IsActive, false), cancellationToken);
        }

        (dbContext.TgBotSettings ?? throw new Exception()).Add(successor);
        await dbContext.SaveChangesAsync(cancellationToken);

        // Any transition that can change how in-flight retranslated requests are routed
        // invalidates them. This is centralized here so every settings transition behaves alike.
        if (InvalidatesPendingRequests(previous, successor))
        {
            var botTokenHash = (dbContext.TgBots
                ?? throw new Exception())
                .FirstOrDefault(b => b.Id == tgBotId)
                ?.BotTokenHash;

            if (botTokenHash is not null)
            {
                abortManager.AbortPendingRequests(botTokenHash);
            }
        }

        return successor;
    }

    private static bool InvalidatesPendingRequests(
        TgBotSettings? previous,
        TgBotSettings successor)
    {
        if (!successor.IsActive)
        {
            return false;
        }

        return previous is null
            || !previous.IsActive
            || previous.CurrentTgSessionId != successor.CurrentTgSessionId
            || previous.OperatingMode != successor.OperatingMode
            || previous.TestingRunActive != successor.TestingRunActive;
    }
    public Task<IEnumerable<TgSession>> GetTgSessionsAsync(
        TgSessionId? tgSessionId,
        CancellationToken cancellationToken,
        string? nonUniqueName = null,
        string? botTokenHash = null,
        DateTimeOptionalInterval? dtmCreatedBetweenIncluding = null,
        DateTimeOptionalInterval? dtmLastUpdatedBetweenIncluding = null,
        SessionOrdering[]? orderBy = null,
        bool includeDeleted = false)
    {
        IQueryable<TgSession> query = dbContext.TgSessions
            ?? throw new Exception();

        if (!includeDeleted)
        {
            query = query.Where(s => !s.IsDeleted);
        }

        if (tgSessionId != null)
        {
            query = query.Where(s => s.Id == tgSessionId);
        }

        query = ApplyStringFilterIfAny(query, s => s.NonUniqueName, nonUniqueName);

        if (!string.IsNullOrWhiteSpace(botTokenHash))
        {
            var tgBotId = GetOrCreateTgBotId(botTokenHash);
            query = query.Where(s => s.TgBotId == tgBotId);
        }

        query = ApplyDateTimeIntervalFilterIfAny(query, s => s.DtmCreated, dtmCreatedBetweenIncluding);
        query = ApplyDateTimeIntervalFilterIfAny(query, s => s.DtmLastUpdated, dtmLastUpdatedBetweenIncluding);

        orderBy ??= [new SessionOrdering(SessionOrderingField.Id, OrderingDirection.Ascending)];

        foreach (var orderByClause in orderBy)
        {
            query = orderByClause.Direction switch
            {
                OrderingDirection.Ascending => query.OrderBy(MakeExpression(orderByClause.Field)),
                OrderingDirection.Descending => query.OrderByDescending(MakeExpression(orderByClause.Field)),
                _ => throw new NotSupportedException(orderByClause.Direction.ToString()),
            };
        }

        return Task.FromResult(query.AsEnumerable());

        IQueryable<TEntity> ApplyDateTimeIntervalFilterIfAny<TEntity>(
            IQueryable<TEntity> query,
            Expression<Func<TEntity, DateTime?>> propertyAccessor,
            DateTimeOptionalInterval? interval)
        {
            var result = query;

            if (dtmCreatedBetweenIncluding is DateTimeOptionalInterval i)
            {
                if (i.From is DateTime @from)
                {
                    result = result.Where(ExpressionBuilder.CreateDateTimeComparison<TEntity>(
                        propertyAccessor,
                        from,
                        ComparisonOperator.GreaterThanOrEqual
                    ));
                }

                if (i.Till is DateTime till)
                {
                    result = result.Where(ExpressionBuilder.CreateDateTimeComparison<TEntity>(
                        propertyAccessor,
                        till,
                        ComparisonOperator.GreaterThanOrEqual
                    ));
                }
            }

            return result;
        }

        IQueryable<TEntity> ApplyStringFilterIfAny<TEntity>(
            IQueryable<TEntity> query,
            Expression<Func<TEntity, string?>> propertyAccessor,
            string? targetValue)
        {
            if (string.IsNullOrWhiteSpace(targetValue))
            {
                return query;
            }

            return query.Where(ExpressionBuilder.CreateStringContainsComparisonWithNullCheck(
                propertyAccessor,
                targetValue,
                StringComparison.InvariantCultureIgnoreCase));
        }

        Expression<Func<TgSession, object?>> MakeExpression(SessionOrderingField field) => field switch
        {
            SessionOrderingField.Id => s => s.Id,
            SessionOrderingField.NonUniqueName => s => s.NonUniqueName,
            SessionOrderingField.DtmCreated => s => s.DtmCreated,
            SessionOrderingField.DtmLastUpdated => s => s.DtmLastUpdated,
            _ => throw new NotSupportedException(field.ToString()),
        };
    }

    public Task<int> CountTgSessionsAsync(
        CancellationToken cancellationToken,
        string? botTokenHash = null,
        bool includeDeleted = false)
    {
        IQueryable<TgSession> query = dbContext.TgSessions
            ?? throw new Exception();

        if (!includeDeleted)
        {
            query = query.Where(s => !s.IsDeleted);
        }

        if (!string.IsNullOrWhiteSpace(botTokenHash))
        {
            var tgBotId = GetOrCreateTgBotId(botTokenHash);
            query = query.Where(s => s.TgBotId == tgBotId);
        }

        return query.CountAsync(cancellationToken);
    }

    public TgSession GetTgSessionById(TgSessionId tgSessionId) =>
        GetTgSessionByIdInternal(tgSessionId);

    public TgSession CreateTgSession(
        string nonUniqueName,
        TgBotId tgBotId,
        TgBotSettingsId? tgBotSettingsId = null)
    {
        var now = timeProvider.GetUtcNow().DateTime;
        var session = new TgSession
        {
            NonUniqueName = nonUniqueName,
            DtmCreated = now,
            DtmLastUpdated = now,
            TgBotId = tgBotId,
        };

        (dbContext.TgSessions
            ?? throw new Exception()).Add(session);

        dbContext.SaveChanges();

        return session;
    }

    public async Task<TgSession?> RenameTgSessionAsync(
        TgSessionId sessionId,
        string newName,
        CancellationToken cancellationToken)
    {
        var session = GetTgSessionByIdInternal(sessionId);

        session.NonUniqueName = newName;
        session.DtmLastUpdated = timeProvider.GetUtcNow().DateTime;

        await dbContext.SaveChangesAsync(cancellationToken);

        return session;
    }

    public async Task UpdateBotCredentialsAsync(
        TgSessionId sessionId,
        CancellationToken cancellationToken,
        string? botName = null,
        long? tgUserId = null)
    {
        if (botName is null && tgUserId is null)
        {
            return;
        }

        var settings = (dbContext.TgBotSettings
            ?? throw new Exception())
            .FirstOrDefault(s => s.CurrentTgSessionId == sessionId);

        if (settings is null)
        {
            return;
        }

        var bot = (dbContext.TgBots
            ?? throw new Exception())
            .FirstOrDefault(b => b.Id == settings.TgBotId);

        if (bot is null)
        {
            return;
        }

        if (botName is not null)
        {
            bot.BotName = botName;
        }

        if (tgUserId is not null)
        {
            bot.TgUserId = tgUserId;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> DeleteTgSessionAsync(
        TgSessionId sessionId,
        CancellationToken cancellationToken)
    {
        var session = (dbContext.TgSessions
            ?? throw new Exception())
            .FirstOrDefault(s => s.Id == sessionId);

        if (session is null)
        {
            return false;
        }

        session.IsDeleted = true;
        session.DtmLastUpdated = timeProvider.GetUtcNow().DateTime;

        // The deleted session becomes not active: clear CurrentTgSessionId for the
        // bot associated with this session, if it was the current one.
        // TgBotSettings is immutable, so use a bulk update instead of mutating rows.
        await (dbContext.TgBotSettings
            ?? throw new Exception())
            .Where(s => s.CurrentTgSessionId == sessionId && s.TgBotId == session.TgBotId)
            .ExecuteUpdateAsync(s => s.SetProperty(s => s.CurrentTgSessionId, (TgSessionId?)null), cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    // public Task<IEnumerable<TgSessionRecord>> GetOrderedRecordsAsync(
    //     CancellationToken cancellationToken,
    //     UpdateOffset? afterOffset = null)
    // {
    //     IQueryable<TgSessionRecord> query = dbContext.TgSessionRawRecords
    //         ?? throw new Exception();

    //     if (afterOffset.HasValue)
    //     {
    //         query = query.Where(r => r.Offset.Offset > afterOffset.Value.Offset);
    //     }

    //     return Task.FromResult(query
    //         .OrderBy(r => r.Offset)
    //         .AsEnumerable());
    // }

    public Task<IEnumerable<TgSessionUpdateRecord>> GetOrderedUpdatesAsync(
        TgSessionId sessionId,
        CancellationToken cancellationToken,
        TgSessionRecordId? fromIncluding = null,
        string? updateType = null,
        bool excludeProducedByBot = false)
    {
        var records = (dbContext.TgSessionRawRecords
            ?? throw new Exception())
            .OfType<TgSessionUpdateRecord>()
            .Where(u => u.Session.Id == sessionId);

        if (fromIncluding.HasValue)
        {
            // Updates are identified by their queue position (the record primary key).
            // This works both for real Telegram updates and for updates produced locally.
            var from = fromIncluding.Value.Value;
            records = records.Where(r => StronglyTypedIdValue.InnerValue(r.Id) >= from);
        }

        if (updateType != null)
        {
            records = records.Where(r => r.UpdateType == updateType);
        }

        if (excludeProducedByBot)
        {
            records = records.Where(r => !r.IsProducedByBot);
        }

        return Task.FromResult(records
            .OrderBy(r => StronglyTypedIdValue.InnerValue(r.Id))
            .AsEnumerable());
    }

    public async Task<TgSessionRecordId?> FindLastReceivedUpdateRecordIdAsync(
        TgSessionId sessionId,
        UpdateOffset botOffset,
        CancellationToken cancellationToken)
    {
        if (botOffset.Value <= 0)
        {
            return null;
        }

        var updates = (dbContext.TgSessionRawRecords
            ?? throw new Exception())
            .OfType<TgSessionUpdateRecord>()
            .Where(u => u.Session.Id == sessionId);

        // The offset was produced by the Emulator if it points directly at a record
        // without a Telegram update ID (locally produced updates use their primary key).
        var previousQueuePosition = botOffset.Value - 1;

        var exactRecord = await updates
            .FirstOrDefaultAsync(u => StronglyTypedIdValue.InnerValue(u.Id) == previousQueuePosition, cancellationToken);

        if (exactRecord is { UpdateId: null, IsProducedByBot: false })
        {
            return exactRecord.Id;
        }

        // Otherwise the offset belongs to the Telegram update ID space. Find the last
        // update whose Telegram ID is lower than the offset (the first one to return).
        var lastTelegramUpdate = await updates
            .Where(u => u.UpdateId.HasValue && StronglyTypedIdValue.InnerValue(u.UpdateId.Value) < botOffset.Value)
            .OrderByDescending(u => StronglyTypedIdValue.InnerValue(u.UpdateId!.Value))
            .FirstOrDefaultAsync(cancellationToken);

        if (lastTelegramUpdate != null)
        {
            return lastTelegramUpdate.Id;
        }

        return exactRecord?.Id;
    }

    public Task<TgSessionRecord?> GetMostRecentRecordAsync(
        CancellationToken cancellationToken)
    {
        return Task.FromResult((dbContext.TgSessionRawRecords
            ?? throw new Exception())
            .OrderByDescending(r => r.Id)
            .FirstOrDefault());
    }

    public async Task RecordBotRequestAsync(
        TgSessionId tgSessionId,
        DateTime timestamp,
        string httpMethod,
        string tgBotApiMethod,
        string queryString,
        IReadOnlyDictionary<string, string> headers,
        string? body,
        CancellationToken cancellationToken)
    {
        var session = GetTgSessionByIdInternal(tgSessionId);

        var sessionSettings = (dbContext.TgBotSettings
            ?? throw new Exception())
            .FirstOrDefault(s => s.CurrentTgSessionId == session.Id && s.IsActive);
        ThrowIfTestRunInProgress(session, sessionSettings);

        await (dbContext.TgSessionRawRecords
            ?? throw new Exception()).AddAsync(
            new TgSessionBotActionRecord
            {
                Session = session,
                Timestamp = timestamp,
                HttpMethod = httpMethod,
                TgBotApiMethod = tgBotApiMethod,
                QueryString = queryString,
                Headers = headers,
                EscapedBody = body,
            },
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<TgSessionRecordId> RecordTgServerResponseAsync(
        TgSessionId tgSessionId,
        DateTime timestamp,
        string statusCode,
        string content,
        CancellationToken cancellationToken)
    {
        var session = GetTgSessionByIdInternal(tgSessionId);

        var sessionSettings = (dbContext.TgBotSettings
            ?? throw new Exception())
            .FirstOrDefault(s => s.CurrentTgSessionId == session.Id && s.IsActive);
        ThrowIfTestRunInProgress(session, sessionSettings);

        var record = new TgSessionServerResponseRecord
        {
            Session = session,
            Timestamp = timestamp,
            StatusCode = statusCode,
            EscapedContent = content,
        };

        await dbContext.AddAsync(record, cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);

        return record.Id;
    }

    public async Task<UpdateOffset> RecordUpdateAsync(
        TgSessionId tgSessionId,
        DateTime timestamp,
        string content,
        string updateType,
        UpdateOffset? updateId,
        TgSessionRecordId? parentId,
        bool isProducedByBot,
        CancellationToken cancellationToken)
    {
        var session = GetTgSessionByIdInternal(tgSessionId);

        var sessionSettings = (dbContext.TgBotSettings
            ?? throw new Exception())
            .FirstOrDefault(s => s.CurrentTgSessionId == session.Id && s.IsActive);
        ThrowIfTestRunInProgress(session, sessionSettings);

        var record = new TgSessionUpdateRecord
        {
            Session = session,
            Timestamp = timestamp,
            EscapedContent = content,
            UpdateType = updateType,
            UpdateId = updateId,
            IsProducedByBot = isProducedByBot,
            ParentId = parentId,
        };

        await (dbContext.TgSessionRawRecords
            ?? throw new Exception()).AddAsync(
            record,
            cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);

        // Locally produced updates have no Telegram ID; their queue identity is the
        // record primary key.
        return updateId ?? new UpdateOffset(record.Id.Value);
    }

    public Task<TgSessionRecordId?> GetLastReceivedUpdateRecordIdAsync(
        TgSessionId tgSessionId,
        CancellationToken cancellationToken)
    {
        var session = GetTgSessionByIdInternal(tgSessionId);

        return Task.FromResult(session.LastReceivedUpdateRecordId);
    }

    public Task SetLastReceivedUpdateRecordIdAsync(
        TgSessionId tgSessionId,
        TgSessionRecordId recordId,
        CancellationToken cancellationToken)
    {
        var session = GetTgSessionByIdInternal(tgSessionId);

        // Never move the cursor backwards: the bot cannot receive an older update
        // after a newer one has already been returned.
        if (!(session.LastReceivedUpdateRecordId?.Value >= recordId.Value))
        {
            session.LastReceivedUpdateRecordId = recordId;
            dbContext.SaveChanges();
        }

        return Task.CompletedTask;
    }

    public async Task<TgSession> BeginTestRunAsync(
        string botTokenHash,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow().DateTime;

        var tgBotId = GetOrCreateTgBotId(botTokenHash);
        var oldSettings = GetActiveSettings(tgBotId);

        await ActivateSuccessorAsync(
            tgBotId,
            oldSettings,
            TgBotSettings.CreateSuccessor(
                oldSettings,
                tgBotId,
                currentTgSessionId: null,
                dtmCreated: now,
                isActive: true,
                operatingMode: OperatingMode.Emulator,
                testingRunActive: true),
            cancellationToken);

        var testSession = new TgSession
        {
            NonUniqueName = $"Test session 1",
            DtmCreated = now,
            DtmLastUpdated = now,
            TgBotId = tgBotId,
        };

        (dbContext.TgSessions
            ?? throw new Exception()).Add(testSession);

        await dbContext.SaveChangesAsync(cancellationToken);

        return testSession;
    }

    public async Task EndTestRunAsync(
        string botTokenHash,
        CancellationToken cancellationToken)
    {
        var tgBotId = GetOrCreateTgBotId(botTokenHash);
        var oldSettings = GetActiveSettings(tgBotId);
        if (oldSettings == null)
        {
            return;
        }

        // Restore the operating mode from the previous (deactivated) settings entity
        // that was active before the test run started. PreviousOperatingMode is no
        // longer stored on the entity; the previous row still exists in the DB.
        var previousSettings = (dbContext.TgBotSettings
            ?? throw new Exception())
            .Where(s => s.TgBotId == tgBotId && !s.TestingRunActive)
            .OrderByDescending(s => s.DtmCreated)
            .FirstOrDefault();

        await ActivateSuccessorAsync(
            tgBotId,
            oldSettings,
            TgBotSettings.CreateSuccessor(
                oldSettings,
                tgBotId,
                currentTgSessionId: oldSettings.CurrentTgSessionId,
                dtmCreated: DateTime.UtcNow,
                isActive: true,
                operatingMode: previousSettings?.OperatingMode,
                testingRunActive: false),
            cancellationToken);
    }

    private TgBotSettings? GetActiveSettings(TgBotId tgBotId)
    {
        var settings = (dbContext.TgBotSettings
            ?? throw new Exception())
            .AsNoTracking()
            .Where(s => s.TgBotId == tgBotId && s.IsActive)
            .ToList();

        if (settings.Count > 1)
        {
            throw new Exception("Application settings corrupted.");
        }

        return settings.SingleOrDefault();
    }

    public TgBotId GetOrCreateTgBotId(string botTokenHash)
    {
        var bot = (dbContext.TgBots
            ?? throw new Exception())
            .FirstOrDefault(b => b.BotTokenHash == botTokenHash);

        if (bot is not null)
        {
            return bot.Id;
        }

        var newBot = new TgBot
        {
            BotTokenHash = botTokenHash,
            DtmCreated = DateTime.UtcNow,
        };

        (dbContext.TgBots ?? throw new Exception()).Add(newBot);
        dbContext.SaveChanges();

        return newBot.Id;
    }

    public TgBotSettings? FindSettingsBySessionId(
        TgSessionId sessionId)
    {
        var settings = (dbContext.TgBotSettings
            ?? throw new Exception())
            .Where(s => s.CurrentTgSessionId == sessionId && s.IsActive)
            .Include(s => s.TgBot)
            .ToList();

        if (settings.Count > 1)
        {
            throw new Exception("Application settings corrupted.");
        }

        return settings.SingleOrDefault();
    }

    public Task<bool> IsTestRunInProgressAsync(
        string botTokenHash,
        CancellationToken cancellationToken)
    {
        var tgBotId = GetOrCreateTgBotId(botTokenHash);
        var settings = (dbContext.TgBotSettings
            ?? throw new Exception())
            .FirstOrDefault(s => s.TgBotId == tgBotId && s.IsActive);

        return Task.FromResult(settings?.TestingRunActive == true);
    }

    public Task<IEnumerable<TgSession>> GetSessionsByTokenAsync(
        string botTokenHash,
        CancellationToken cancellationToken)
    {
        var tgBotId = GetOrCreateTgBotId(botTokenHash);
        var sessions = (dbContext.TgSessions
            ?? throw new Exception())
            .Where(s => !s.IsDeleted && s.TgBotId == tgBotId)
            .OrderBy(s => s.Id)
            .AsEnumerable();

        return Task.FromResult(sessions);
    }

    private static void ThrowIfTestRunInProgress(TgSession session, TgBotSettings? sessionSettings)
    {
        if (sessionSettings is null)
        {
            return;
        }

        if (sessionSettings.TestingRunActive && sessionSettings.CurrentTgSessionId != session.Id)
        {
            throw new Exception(
                $"A test run is in progress for bot [{sessionSettings.TgBotId}]. " +
                $"Session [{session.Id}] is not the current test session and cannot receive updates.");
        }
    }

    private TgSession GetTgSessionByIdInternal(TgSessionId tgSessionId)
    {
        var sessions = (dbContext.TgSessions
            ?? throw new Exception())
            .Where(s => s.Id == tgSessionId)
            .ToList();

        if (sessions.Count > 1)
        {
            throw new Exception("Data about Telegram sessions corrupted.");
        }

        if (sessions.Count == 0)
        {
            throw new Exception($"Telegram session with ID [{tgSessionId}] not found.");
        }

        return sessions.Single();
    }
}
