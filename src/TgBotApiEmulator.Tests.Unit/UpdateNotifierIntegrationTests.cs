using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Telegram.Bot.Types;
using TgBotApiEmulator.Application;
using TgBotApiEmulator.Storage.Contracts;
using TgBotApiEmulator.Contracts;
using TgBotApiEmulator.Storage;
using TgBotApiEmulator.Utilities;

namespace TgBotApiEmulator.Tests;

public class UpdateNotifierIntegrationTests
{
    private SqliteConnection? _connection;
    private TgBotSessionContext? _dbContext;
    private RecordingProxyFacade? _facade;
    private UpdateNotifier? _notifier;
    private UpdateReader? _reader;
    private Mock<IUpdateBroadcaster>? _broadcasterMock;
    private TgSessionId _sessionA;
    private TgSessionId _sessionB;

    [SetUp]
    public async Task SetUp()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        await _connection.OpenAsync();

        var options = new DbContextOptionsBuilder<TgBotSessionContext>()
            .UseSqlite(_connection)
            .Options;

        _dbContext = new TgBotSessionContext(options);
        await _dbContext.Database.EnsureCreatedAsync();

        var abortManagerMock = new Mock<IRetranslatedRequestManager>();
        var storage = new TgBotSessionStorage(_dbContext, TimeProvider.System, abortManagerMock.Object);
        var jsonOptions = new OptionsWrapper<Microsoft.AspNetCore.Mvc.JsonOptions>(new Microsoft.AspNetCore.Mvc.JsonOptions());
        new JsonSerializerConfig().Configure(jsonOptions.Value);

        _broadcasterMock = new Mock<IUpdateBroadcaster>();
        _notifier = new UpdateNotifier();

        _facade = new RecordingProxyFacade(
            storage,
            storage,
            jsonOptions,
            _broadcasterMock.Object,
            _notifier,
            TimeProvider.System);

        _reader = new UpdateReader(_facade, new Clock(), _notifier);

        _sessionA = (await _facade.GetOrCreateSessionAsync(HashHelper.Hash("tokenA"), CancellationToken.None)).Id;
        _sessionB = (await _facade.GetOrCreateSessionAsync(HashHelper.Hash("tokenB"), CancellationToken.None)).Id;
    }

    [TearDown]
    public async Task TearDown()
    {
        if (_dbContext != null)
        {
            await _dbContext.DisposeAsync();
        }

        if (_connection != null)
        {
            await _connection.DisposeAsync();
        }
    }

    /// <summary>
    /// A waiter is woken promptly when an update for its session is recorded, instead of
    /// polling to timeout. The recording point itself notifies, without explicit calls.
    /// </summary>
    [Test]
    public async Task WaitForUpdateAsync_ReturnsPromptlyWhenUpdateRecorded()
    {
        // Arrange
        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var waitTask = _reader!.WaitForUpdateAsync(
            _sessionA,
            new TgSessionRecordId(0),
            _ => true,
            TimeSpan.FromSeconds(10),
            cts.Token);

        // Act: record an update for session A; RecordingProxyFacade notifies waiters.
        await _facade!.RecordUpdateAsync(
            _sessionA,
            new Update { Message = new Message { Text = "hello" } },
            CancellationToken.None);

        // Assert: the waiter completes promptly with the update.
        var (update, elapsed, _) = await waitTask;
        Assert.That(update, Is.Not.Null);
        Assert.That(update!.Message?.Text, Is.EqualTo("hello"));
        Assert.That(elapsed.TotalMilliseconds, Is.LessThan(1000));
    }

    /// <summary>
    /// A waiter for one session is not woken by an update recorded for another session.
    /// </summary>
    [Test]
    public async Task WaitForUpdateAsync_PerSessionScope_DoesNotWakeOnOtherSession()
    {
        // Arrange: start a waiter for session A with nothing recorded for it yet.
        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var waitTask = _reader!.WaitForUpdateAsync(
            _sessionA,
            new TgSessionRecordId(0),
            _ => true,
            TimeSpan.FromSeconds(10),
            cts.Token);

        // Act: record an update for session B only.
        await _facade!.RecordUpdateAsync(
            _sessionB,
            new Update { Message = new Message { Text = "for B" } },
            CancellationToken.None);

        // Assert: the waiter for session A stays un-woken for a short window
        // (updates for another session must not wake it). The waiter is blocked on
        // the notifier during this delay, so no concurrent EF access occurs.
        await Task.Delay(250);
        Assert.That(waitTask.IsCompleted, Is.False, "Session A waiter was woken by an update for session B.");

        // Now record an update for session A -> the waiter completes.
        await _facade!.RecordUpdateAsync(
            _sessionA,
            new Update { Message = new Message { Text = "for A" } },
            CancellationToken.None);

        var (update, _, _) = await waitTask;
        Assert.That(update, Is.Not.Null);
        Assert.That(update!.Message?.Text, Is.EqualTo("for A"));
    }

    /// <summary>
    /// The recording point broadcasts exactly once per recorded update: the notifier only
    /// signals waiters and does not broadcast a second time.
    /// </summary>
    [Test]
    public async Task RecordUpdateAsync_BroadcastsExactlyOnce()
    {
        // Act
        await _facade!.RecordUpdateAsync(
            _sessionA,
            new Update { Message = new Message { Text = "once" } },
            CancellationToken.None);

        // Assert
        _broadcasterMock!.Verify(
            b => b.BroadcastAsync(_sessionA),
            Times.Once);
    }
}
