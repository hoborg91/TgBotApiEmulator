using System.Diagnostics;
using System.Text.Json;
using TgBotApiEmulator.Tests.EndToEnd.Scenario;
using TgBotSample;

namespace TgBotApiEmulator.Tests.EndToEnd;

/// <summary>
/// End-to-end test of the record-and-replay workflow (UST-1): the Sample Bot records a
/// conversation against a mocked Telegram, then the generated Postman collection is run
/// against the same Emulator.
/// </summary>
public class EndToEndTests
{
    private const string BotToken = "1234567891:abcdefghijklmnopqrstuvwxyz123456789";

    // Begin test run + 5 recorded updates + End test run.
    private const int ExpectedCollectionItemCount = 7;

    // WARNING. The log shows TaskCanceledException and RequestException.
    // The presence of this exceptions is not enough to consider test failing.
    // If the test passes (even with the exceptions in log mentioned above)
    // it is considered passing successfully.
    [Test]
    public async Task RecordThenReplay_Scenario1_CollectionPasses()
    {
        var scenario = ScenarioLoader.Load("scenario-1");
        var handler = new ScenarioHttpMessageHandler(scenario.Exchanges);
        await using var emulator = EmulatorHost.Start(handler);

        using var botCts = new CancellationTokenSource();
        var botTask = SampleBot.RunAsync(BotToken, emulator.BaseUrl, botCts.Token);

        try
        {
            // Phase 1: the bot talks to the mocked Telegram through the middleware.
            await handler.Completion.WaitAsync(TimeSpan.FromMinutes(1));

            using var client = emulator.CreateClient();
            var collection = await WaitForCollectionAsync(client, TimeSpan.FromSeconds(30));
            var collectionPath = Path.Combine(Path.GetTempPath(), $"tgbot-e2e-{Guid.NewGuid():N}.json");
            await File.WriteAllTextAsync(collectionPath, collection);

            try
            {
                // Phase 2: "Begin test run" switches the Emulator to Emulator mode and
                // creates a fresh session, then the collection replays the conversation.
                var (exitCode, output) = await RunNewmanAsync(collectionPath, emulator.BaseUrl);
                Assert.That(
                    exitCode,
                    Is.EqualTo(0),
                    $"The Postman collection run failed.{Environment.NewLine}{output}");
            }
            finally
            {
                File.Delete(collectionPath);
            }
        }
        finally
        {
            await botCts.CancelAsync();
            try
            {
                await botTask;
            }
            catch (OperationCanceledException)
            {
                // Expected on shutdown.
            }
        }
    }

    private static async Task<string> WaitForCollectionAsync(HttpClient client, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        string? last = null;

        while (DateTime.UtcNow < deadline)
        {
            last = await client.GetStringAsync($"/test/bot/{BotToken}/postman-collection");
            if (CountCollectionItems(last) >= ExpectedCollectionItemCount)
            {
                return last;
            }

            await Task.Delay(200);
        }

        throw new TimeoutException(
            $"The Postman collection did not reach {ExpectedCollectionItemCount} items. Last content: {last}");
    }

    private static int CountCollectionItems(string collectionJson)
    {
        using var document = JsonDocument.Parse(collectionJson);

        return document.RootElement.TryGetProperty("item", out var items)
            ? items.GetArrayLength()
            : 0;
    }

    private static async Task<(int ExitCode, string Output)> RunNewmanAsync(string collectionPath, string baseUrl)
    {
        using var process = new Process { StartInfo = CreateNewmanStartInfo(collectionPath, baseUrl) };
        process.Start();

        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();

        using var timeoutCts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("The newman run timed out.");
        }

        var output = $"{await stdout}{Environment.NewLine}{await stderr}";

        return (process.ExitCode, output);
    }

    private static ProcessStartInfo CreateNewmanStartInfo(string collectionPath, string baseUrl)
    {
        var arguments =
            $"run \"{collectionPath}\" --env-var \"emulatorUrl={baseUrl}\" " +
            $"--env-var \"botToken={BotToken}\" --reporters cli";

        var isWindows = OperatingSystem.IsWindows();
        var fileName = isWindows ? "cmd.exe" : "newman";
        var fullArguments = isWindows ? $"/c newman {arguments}" : arguments;

        return new ProcessStartInfo(fileName, fullArguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
    }
}
