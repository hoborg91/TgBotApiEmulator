using TgBotSample;

var token = Environment.GetEnvironmentVariable("TOKEN");

if (string.IsNullOrWhiteSpace(token))
{
    Console.WriteLine("Bot token is not set. You can set token in either of the following ways.");
    Console.WriteLine("- Set environment variable TOKEN. Example for PowerShell: $Env:TOKEN = \"1234567891:abcdefghijklmnopqrstuvwxyz123456789\"");
    Console.WriteLine("- If you use IDE, set token in corresponding settings. Example: Project Properties > Debug > Launch profiles UI > Environment variables.");
    Console.WriteLine("- If you has access to the source code, hardcode it (not recommended).");
    return;
}

var cmdLineArgs = Environment.GetCommandLineArgs();
var baseUrl = cmdLineArgs.Length > 1
    ? cmdLineArgs[1]
    : "https://api.telegram.org";

using var cts = new CancellationTokenSource();

if (Console.IsInputRedirected)
{
    // Non-interactive run (for example, spawned by tests): stop on Ctrl+C.
    Console.CancelKeyPress += (_, eventArgs) =>
    {
        eventArgs.Cancel = true;
        cts.Cancel();
    };
}

var botTask = SampleBot.RunAsync(token, baseUrl, cts.Token);

if (!Console.IsInputRedirected)
{
    Console.WriteLine("Press Escape to terminate");
    while (Console.ReadKey(true).Key != ConsoleKey.Escape)
    {
    }
    cts.Cancel();
}

try
{
    await botTask;
}
catch (OperationCanceledException)
{
    // Normal shutdown.
}
