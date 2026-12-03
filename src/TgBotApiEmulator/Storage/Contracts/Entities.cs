using TgBotApiEmulator.Contracts;

namespace TgBotApiEmulator.Storage.Contracts.Entities;

internal class TgBot
{
    public TgBotId Id { get; set; }
    public required string BotTokenHash { get; set; }
    public string? BotName { get; set; }
    public long? TgUserId { get; set; }
    public DateTime DtmCreated { get; set; }

    public virtual ICollection<TgSession> Sessions { get; set; } = [];
    public virtual ICollection<TgBotSettings> Settings { get; set; } = [];
}

internal class TgBotSettings
{
    public TgBotSettingsId Id { get; init; }
    public TgBotId TgBotId { get; init; }
    public virtual TgBot TgBot { get; init; } = null!;
    public OperatingMode OperatingMode { get; init; } = OperatingMode.RecordingProxy;
    public bool IsActive { get; init; }
    public DateTime DtmCreated { get; init; }
    public TgSessionId? CurrentTgSessionId { get; init; }

    /// <summary>
    /// Whether a test run is currently active for this bot token. While true, only
    /// the current session may receive new updates; all other sessions are blocked.
    /// </summary>
    public bool TestingRunActive { get; init; }

    /// <summary>
    /// Creates a successor settings entity that inherits properties from
    /// <paramref name="previous"/> with the specified overrides. All property
    /// inheritance logic lives here so call sites don't duplicate it.
    /// </summary>
    internal static TgBotSettings CreateSuccessor(
        TgBotSettings? previous,
        TgBotId tgBotId,
        TgSessionId? currentTgSessionId = null,
        DateTime? dtmCreated = null,
        bool? isActive = null,
        OperatingMode? operatingMode = null,
        bool? testingRunActive = null)
    {
        return new TgBotSettings
        {
            TgBotId = previous?.TgBotId ?? tgBotId,
            CurrentTgSessionId = currentTgSessionId ?? previous?.CurrentTgSessionId,
            DtmCreated = dtmCreated ?? DateTime.UtcNow,
            IsActive = isActive ?? previous?.IsActive ?? false,
            OperatingMode = operatingMode ?? previous?.OperatingMode ?? OperatingMode.RecordingProxy,
            TestingRunActive = testingRunActive ?? previous?.TestingRunActive ?? false,
        };
    }
}

internal class TgSession
{
    public TgSessionId Id { get; set; }
    public required string NonUniqueName { get; set; }
    public DateTime DtmCreated { get; set; }
    public DateTime DtmLastUpdated { get; set; }

    /// <summary>
    /// Foreign key to the bot this session belongs to.
    /// </summary>
    public TgBotId TgBotId { get; init; }
    public virtual TgBot TgBot { get; init; } = null!;

    /// <summary>
    /// Soft-delete flag. Deleted sessions are excluded from session list queries
    /// and are not shown to the user. The record itself is kept in the database.
    /// </summary>
    public bool IsDeleted { get; set; }

    /// <summary>
    /// The primary key of the last update record returned to the bot.
    /// Unlike the Telegram update ID, this cursor also works for updates produced
    /// by the Emulator, which do not have a Telegram update ID.
    /// </summary>
    public TgSessionRecordId? LastReceivedUpdateRecordId { get; set; }

    public virtual ICollection<TgSessionRecord> Records { get; set; } = [];
}

internal abstract class TgSessionRecord
{
    public TgSessionRecordId Id { get; set; }
    public required virtual TgSession Session { get; set; }
    public TgSessionRecordId? ParentId { get; set; }
    public virtual TgSessionRecord? Parent { get; set; }
    public virtual ICollection<TgSessionRecord> Children { get; set; } = [];
    public DateTime Timestamp { get; set; }
}

internal class TgSessionBotActionRecord : TgSessionRecord
{
    public required string HttpMethod { get; set; }
    public required string TgBotApiMethod { get; set; }
    public required string QueryString { get; set; }
    public IReadOnlyDictionary<string, string>? Headers { get; set; }
    public required string? EscapedBody { get; set; }
}

internal class TgSessionServerResponseRecord : TgSessionRecord
{
    public required string StatusCode { get; set; }
    public required string EscapedContent { get; set; }
}

internal class TgSessionUpdateRecord : TgSessionRecord
{
    public required string EscapedContent { get; set; }
    public required string UpdateType { get; set; }

    /// <summary>
    /// The ID of the update in the Telegram update ID space, if the update came from
    /// Telegram servers. Locally produced updates do not have such an ID: their queue
    /// identity is the record primary key (<see cref="TgSessionRecord.Id"/>).
    /// </summary>
    public UpdateOffset? UpdateId { get; set; }

    /// <summary>
    /// Whether the update was produced by the bot itself (for example, a message sent
    /// via sendMessage or a reaction set via setMessageReaction).
    /// </summary>
    public bool IsProducedByBot { get; set; }
}
