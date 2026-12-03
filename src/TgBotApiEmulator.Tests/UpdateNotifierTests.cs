using TgBotApiEmulator.Application;
using TgBotApiEmulator.Contracts;

namespace TgBotApiEmulator.Tests;

public class UpdateNotifierTests
{
    private readonly TgSessionId _sessionA = new(1);
    private readonly TgSessionId _sessionB = new(2);
    private UpdateNotifier? _sut;

    private UpdateNotifier Sut => _sut ?? throw new InvalidOperationException("SUT is not initialized.");

    [SetUp]
    public void SetUp()
    {
        _sut = new UpdateNotifier();
    }

    /// <summary>
    /// A notification raised before the waiter starts waiting is not lost.
    /// </summary>
    [Test]
    public async Task Notify_BeforeWait_CompletesImmediately()
    {
        // Arrange
        var version = Sut.GetVersion(_sessionA);
        Sut.Notify(_sessionA);

        // Act
        var wait = Sut.WaitForChangeAsync(_sessionA, version, TimeSpan.FromSeconds(5));

        // Assert
        await wait.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.That(Sut.GetVersion(_sessionA), Is.GreaterThan(version));
    }

    /// <summary>
    /// A waiter is completed by a notification for its own session.
    /// </summary>
    [Test]
    public async Task Notify_WhileWaiting_CompletesWaiter()
    {
        // Arrange
        var version = Sut.GetVersion(_sessionA);
        var wait = Sut.WaitForChangeAsync(_sessionA, version, TimeSpan.FromSeconds(5));
        Assert.That(wait.IsCompleted, Is.False);

        // Act
        Sut.Notify(_sessionA);

        // Assert
        await wait.WaitAsync(TimeSpan.FromSeconds(1));
    }

    /// <summary>
    /// A waiter is not completed by a notification for another session.
    /// </summary>
    [Test]
    public async Task Notify_OtherSession_DoesNotCompleteWaiter()
    {
        // Arrange
        var version = Sut.GetVersion(_sessionA);
        var wait = Sut.WaitForChangeAsync(_sessionA, version, TimeSpan.FromMilliseconds(200));

        // Act
        Sut.Notify(_sessionB);

        // Assert: the wait ends only by its own timeout.
        await wait.WaitAsync(TimeSpan.FromSeconds(1));
        Assert.That(wait.IsCompleted, Is.True);
        Assert.That(Sut.GetVersion(_sessionA), Is.EqualTo(version));
    }

    /// <summary>
    /// Repeated waits and timeouts must not accumulate per-session state.
    /// </summary>
    [Test]
    public async Task RepeatedWaits_DoNotAccumulateState()
    {
        // Arrange
        var version = Sut.GetVersion(_sessionA);

        // Act
        for (var i = 0; i < 50; i++)
        {
            await Sut.WaitForChangeAsync(_sessionA, version, TimeSpan.FromMilliseconds(1));
        }

        // Assert
        Assert.That(Sut.TrackedSessionCount, Is.EqualTo(1));
    }
}
