using TgBotApiEmulator.Contracts;
using TgBotApiEmulator.Storage.Contracts.Entities;

namespace TgBotApiEmulator.Storage.Contracts;

internal interface ISettingsStorage
{
    TgSessionId? FindCurrentTgSessionAsync(
        string botTokenHash);

    Task<TgSessionId> SetCurrentTgSessionAsync(
        string botTokenHash,
        TgSessionId tgSessionId,
        CancellationToken cancellationToken);

    Task<OperatingMode?> FindOperatingModeAsync(
        string botTokenHash,
        CancellationToken cancellationToken);

    Task SetOperatingModeAsync(
        string botTokenHash,
        OperatingMode operatingMode,
        CancellationToken cancellationToken);

    /// <summary>
    /// Deactivates the current active <see cref="TgBotSettings"/> for <paramref name="tgBotId"/>
    /// and activates <paramref name="successor"/> as the new active one. All TgBotSettings
    /// lifecycle (deactivate old + add new + save) happens here, in one place. When the
    /// successor changes the current session, the operating mode or the test-run state,
    /// pending retranslated requests for the bot are aborted.
    /// </summary>
    Task<TgBotSettings> ActivateSuccessorAsync(
        TgBotId tgBotId,
        TgBotSettings? previous,
        TgBotSettings successor,
        CancellationToken cancellationToken);

    TgBotSettings? FindSettingsBySessionId(
        TgSessionId sessionId);
}
