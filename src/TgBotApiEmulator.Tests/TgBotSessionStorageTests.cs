using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using TgBotApiEmulator.Application;
using TgBotApiEmulator.Contracts;
using TgBotApiEmulator.Storage;

namespace TgBotApiEmulator.Tests;

public class TgBotSessionStorageTests
{
    private static DbContextOptions<TgBotSessionContext> CreateOptions(SqliteConnection connection)
        => new DbContextOptionsBuilder<TgBotSessionContext>()
            .UseSqlite(connection)
            .Options;

    private static async Task<SqliteConnection> OpenInMemoryConnectionAsync()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var dbContext = new TgBotSessionContext(CreateOptions(connection));
        await dbContext.Database.EnsureCreatedAsync();
        return connection;
    }

    /// <summary>
    /// BUG-1. Updates produced by the bot must be stored but must not be returned
    /// when updates are requested for the bot.
    /// </summary>
    [Test]
    public async Task GetOrderedUpdates_ExcludesBotProducedUpdates_WhenRequested()
    {
        // Arrange
        await using var connection = await OpenInMemoryConnectionAsync();
        await using var dbContext = new TgBotSessionContext(CreateOptions(connection));
        var storage = new TgBotSessionStorage(dbContext, TimeProvider.System, new RetranslatedRequestManager());
        var session = storage.CreateTgSession("session", storage.GetOrCreateTgBotId("hash"));

        await storage.RecordUpdateAsync(
            session.Id,
            DateTime.UtcNow,
            "{\"update_id\":12345}",
            "Message",
            new UpdateOffset(12345),
            parentId: null,
            isProducedByBot: false,
            cancellationToken: CancellationToken.None);

        await storage.RecordUpdateAsync(
            session.Id,
            DateTime.UtcNow,
            "{\"message\":{\"text\":\"qwerty\"}}",
            "Message",
            updateId: null,
            parentId: null,
            isProducedByBot: false,
            cancellationToken: CancellationToken.None);

        var ownRecordId = await storage.RecordUpdateAsync(
            session.Id,
            DateTime.UtcNow,
            "{\"message\":{\"text\":\"Text length: 6.\"}}",
            "Message",
            updateId: null,
            parentId: null,
            isProducedByBot: true,
            cancellationToken: CancellationToken.None);

        // Act
        var all = (await storage.GetOrderedUpdatesAsync(
            session.Id,
            CancellationToken.None)).ToArray();
        var visibleToBot = (await storage.GetOrderedUpdatesAsync(
            session.Id,
            CancellationToken.None,
            excludeProducedByBot: true)).ToArray();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(all, Has.Length.EqualTo(3));
            Assert.That(
                all.Single(r => r.IsProducedByBot).Id,
                Is.EqualTo(new TgSessionRecordId(ownRecordId.Value)));

            // Locally produced updates must not receive artificial Telegram update IDs.
            Assert.That(all.Single(r => r.UpdateId.HasValue).UpdateId!.Value.Value, Is.EqualTo(12345));
            Assert.That(all.Count(r => r.UpdateId == null), Is.EqualTo(2));

            Assert.That(
                visibleToBot.Select(r => r.Id),
                Is.EqualTo(all
                    .Where(r => !r.IsProducedByBot)
                    .Select(r => r.Id)));
            Assert.That(visibleToBot.Any(r => r.IsProducedByBot), Is.False);
        });
    }

    /// <summary>
    /// BUG-1 reproduction. After recording proxy mode is turned off, the bot passes the
    /// offset from the real Telegram ID space. The Emulator must resolve it to the last
    /// natural update record and must not mistake the bot's own reply for that update.
    /// </summary>
    [Test]
    public async Task FindLastReceivedUpdateRecordId_TelegramOffset_IgnoresBotProducedUpdate()
    {
        // Arrange
        await using var connection = await OpenInMemoryConnectionAsync();
        await using var dbContext = new TgBotSessionContext(CreateOptions(connection));
        var storage = new TgBotSessionStorage(dbContext, TimeProvider.System, new RetranslatedRequestManager());
        var session = storage.CreateTgSession("session", storage.GetOrCreateTgBotId("hash"));

        await storage.RecordUpdateAsync(
            session.Id,
            DateTime.UtcNow,
            "{\"update_id\":12345}",
            "Message",
            new UpdateOffset(12345),
            parentId: null,
            isProducedByBot: false,
            cancellationToken: CancellationToken.None);

        var ownRecordId = await storage.RecordUpdateAsync(
            session.Id,
            DateTime.UtcNow,
            "{\"message\":{\"text\":\"Text length: 4.\"}}",
            "Message",
            updateId: null,
            parentId: null,
            isProducedByBot: true,
            cancellationToken: CancellationToken.None);

        // Act
        var lastReceived = await storage.FindLastReceivedUpdateRecordIdAsync(
            session.Id,
            new UpdateOffset(12346),
            CancellationToken.None);

        var updatesForBot = (await storage.GetOrderedUpdatesAsync(
            session.Id,
            CancellationToken.None,
            fromIncluding: new TgSessionRecordId(lastReceived!.Value.Value + 1),
            excludeProducedByBot: true)).ToArray();

        var updatesIncludingOwn = (await storage.GetOrderedUpdatesAsync(
            session.Id,
            CancellationToken.None,
            fromIncluding: new TgSessionRecordId(lastReceived.Value.Value + 1))).ToArray();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(lastReceived.Value.Value, Is.Not.EqualTo(ownRecordId.Value));
            Assert.That(updatesForBot, Is.Empty);

            // The own update is still visible to TestController/AssertController.
            Assert.That(
                updatesIncludingOwn.Select(r => r.Id),
                Is.EqualTo([new TgSessionRecordId(ownRecordId.Value)]));
        });
    }

    /// <summary>
    /// When the bot already works with Emulator queue positions, the offset points
    /// directly at the last delivered update record.
    /// </summary>
    [Test]
    public async Task FindLastReceivedUpdateRecordId_EmulatorOffset_ReturnsPreviousRecord()
    {
        // Arrange
        await using var connection = await OpenInMemoryConnectionAsync();
        await using var dbContext = new TgBotSessionContext(CreateOptions(connection));
        var storage = new TgBotSessionStorage(dbContext, TimeProvider.System, new RetranslatedRequestManager());
        var session = storage.CreateTgSession("session", storage.GetOrCreateTgBotId("hash"));

        var first = await storage.RecordUpdateAsync(
            session.Id,
            DateTime.UtcNow,
            "{\"message\":{\"text\":\"qwerty\"}}",
            "Message",
            updateId: null,
            parentId: null,
            isProducedByBot: false,
            cancellationToken: CancellationToken.None);

        var own = await storage.RecordUpdateAsync(
            session.Id,
            DateTime.UtcNow,
            "{\"message\":{\"text\":\"Text length: 6.\"}}",
            "Message",
            updateId: null,
            parentId: null,
            isProducedByBot: true,
            cancellationToken: CancellationToken.None);

        // Act
        var lastReceived = await storage.FindLastReceivedUpdateRecordIdAsync(
            session.Id,
            new UpdateOffset(first.Value + 1),
            CancellationToken.None);

        var updatesForBot = (await storage.GetOrderedUpdatesAsync(
            session.Id,
            CancellationToken.None,
            fromIncluding: new TgSessionRecordId(lastReceived!.Value.Value + 1),
            excludeProducedByBot: true)).ToArray();

        // Assert
        Assert.Multiple(() =>
        {
            Assert.That(lastReceived.Value.Value, Is.EqualTo(first.Value));
            Assert.That(lastReceived.Value.Value, Is.Not.EqualTo(own.Value));
            Assert.That(updatesForBot, Is.Empty);
        });
    }

    /// <summary>
    /// Deleted sessions are excluded from the session list and become not active:
    /// CurrentTgSessionId is cleared for the bot when its current session is deleted.
    /// </summary>
    [Test]
    public async Task DeleteTgSessionAsync_ExcludesDeletedFromList_AndClearsCurrentSession()
    {
        // Arrange
        await using var connection = await OpenInMemoryConnectionAsync();
        await using var dbContext = new TgBotSessionContext(CreateOptions(connection));
        var storage = new TgBotSessionStorage(dbContext, TimeProvider.System, new RetranslatedRequestManager());

        var s1 = storage.CreateTgSession("session1", storage.GetOrCreateTgBotId("hash"));
        var s2 = storage.CreateTgSession("session2", storage.GetOrCreateTgBotId("hash"));
        await storage.SetCurrentTgSessionAsync("hash", s1.Id, CancellationToken.None);

        var allBefore = (await storage.GetTgSessionsAsync(null, CancellationToken.None)).ToArray();
        Assert.That(allBefore, Has.Length.EqualTo(2));

        // Act: delete the current session
        var deleted = await storage.DeleteTgSessionAsync(s1.Id, CancellationToken.None);

        // Assert
        var remaining = (await storage.GetTgSessionsAsync(null, CancellationToken.None)).ToArray();
        Assert.Multiple(() =>
        {
            Assert.That(deleted, Is.True);

            // Excluded from the session list
            Assert.That(remaining.Select(s => s.Id), Is.EqualTo([s2.Id]));

            // The session record still exists but is marked deleted
            var s1Record = (dbContext.TgSessions ?? throw new Exception()).Single(s => s.Id == s1.Id);
            Assert.That(s1Record.IsDeleted, Is.True);

            // Current session cleared for the bot -> not active
            Assert.That(storage.FindCurrentTgSessionAsync("hash"), Is.Null);
        });

        // Deleting a non-existent session returns false
        Assert.That(
            await storage.DeleteTgSessionAsync(new TgSessionId(999), CancellationToken.None),
            Is.False);
    }

    /// <summary>
    /// Switching the active session aborts any in-flight retranslated request for the
    /// bot, so a long-polling getUpdates that captured the previous session id does not
    /// record its response under the stale session.
    /// </summary>
    [Test]
    public async Task SetCurrentTgSessionAsync_AbortsPendingRetranslatedRequests()
    {
        // Arrange
        await using var connection = await OpenInMemoryConnectionAsync();
        await using var dbContext = new TgBotSessionContext(CreateOptions(connection));
        var abortManager = new Mock<IRetranslatedRequestManager>();
        var storage = new TgBotSessionStorage(dbContext, TimeProvider.System, abortManager.Object);

        // Act
        await storage.SetCurrentTgSessionAsync("hash", new TgSessionId(1), CancellationToken.None);

        // Assert
        abortManager.Verify(m => m.AbortPendingRequests("hash"), Times.Once);
    }

    /// <summary>
    /// Changing the operating mode invalidates in-flight retranslated requests, because
    /// they would otherwise record responses under the previous mode.
    /// </summary>
    [Test]
    public async Task SetOperatingModeAsync_ChangedMode_AbortsPendingRetranslatedRequests()
    {
        // Arrange
        await using var connection = await OpenInMemoryConnectionAsync();
        await using var dbContext = new TgBotSessionContext(CreateOptions(connection));
        var abortManager = new Mock<IRetranslatedRequestManager>();
        var storage = new TgBotSessionStorage(dbContext, TimeProvider.System, abortManager.Object);

        await storage.SetOperatingModeAsync("hash", OperatingMode.Emulator, CancellationToken.None);
        abortManager.Invocations.Clear();

        // Act
        await storage.SetOperatingModeAsync("hash", OperatingMode.RecordingProxy, CancellationToken.None);

        // Assert
        abortManager.Verify(m => m.AbortPendingRequests("hash"), Times.Once);
    }

    /// <summary>
    /// Re-applying the same operating mode creates a new settings record but changes nothing,
    /// so it must not abort in-flight retranslated requests.
    /// </summary>
    [Test]
    public async Task SetOperatingModeAsync_SameMode_DoesNotAbortPendingRetranslatedRequests()
    {
        // Arrange
        await using var connection = await OpenInMemoryConnectionAsync();
        await using var dbContext = new TgBotSessionContext(CreateOptions(connection));
        var abortManager = new Mock<IRetranslatedRequestManager>();
        var storage = new TgBotSessionStorage(dbContext, TimeProvider.System, abortManager.Object);

        await storage.SetOperatingModeAsync("hash", OperatingMode.Emulator, CancellationToken.None);
        abortManager.Invocations.Clear();

        // Act
        await storage.SetOperatingModeAsync("hash", OperatingMode.Emulator, CancellationToken.None);

        // Assert
        abortManager.Verify(m => m.AbortPendingRequests("hash"), Times.Never);
    }

    /// <summary>
    /// Starting a test run switches the mode and the test-run state, so in-flight
    /// retranslated requests must be aborted.
    /// </summary>
    [Test]
    public async Task BeginTestRunAsync_AbortsPendingRetranslatedRequests()
    {
        // Arrange
        await using var connection = await OpenInMemoryConnectionAsync();
        await using var dbContext = new TgBotSessionContext(CreateOptions(connection));
        var abortManager = new Mock<IRetranslatedRequestManager>();
        var storage = new TgBotSessionStorage(dbContext, TimeProvider.System, abortManager.Object);

        // Act
        await storage.BeginTestRunAsync("hash", CancellationToken.None);

        // Assert
        abortManager.Verify(m => m.AbortPendingRequests("hash"), Times.Once);
    }
}
