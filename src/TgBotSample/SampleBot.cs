using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace TgBotSample;

/// <summary>
/// The sample bot logic, shared by the console entry point and the end-to-end tests.
/// </summary>
public static class SampleBot
{
    /// <summary>
    /// Runs the sample bot against the given Telegram API base URL until
    /// <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    public static async Task RunAsync(
        string token,
        string baseUrl,
        CancellationToken cancellationToken)
    {
        var bot = new TelegramBotClient(
            new TelegramBotClientOptions(token, baseUrl),
            cancellationToken: cancellationToken);

        var me = await bot.GetMe(cancellationToken: cancellationToken);
        await bot.DeleteWebhook(cancellationToken: cancellationToken);
        await bot.DropPendingUpdates(cancellationToken: cancellationToken);

        bot.OnError += OnError;
        bot.OnMessage += OnMessage;

        Console.WriteLine($"@{me.Username} is running...");

        await Task.Delay(Timeout.Infinite, cancellationToken);

        async Task OnError(Exception exception, HandleErrorSource source)
        {
            Console.WriteLine(exception);
            await Task.Delay(2000, cancellationToken);
        }

        async Task OnMessage(Message msg, UpdateType type)
        {
            if (msg.Text is not { } text)
            {
                Console.WriteLine($"Received a message of type {msg.Type}");
                return;
            }

            Console.WriteLine($"Received message: {text}");

            if (text.Equals("reaction", StringComparison.InvariantCultureIgnoreCase))
            {
                await bot.SetMessageReaction(msg.Chat.Id, msg.MessageId, [(ReactionTypeEmoji)"👍"], cancellationToken: cancellationToken);
            }
            await bot.SendMessage(msg.Chat, $"Text length: {text.Length}.", cancellationToken: cancellationToken);
        }
    }
}
