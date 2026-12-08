using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TgBotApiEmulator.Tests.EndToEnd.Scenario;

namespace TgBotApiEmulator.Tests.EndToEnd;

/// <summary>
/// Hosts the Emulator in-process on a real Kestrel port, with the outbound Telegram
/// client replaced by the scenario playback mock. A real port is required so that the
/// external collection runner (newman) can reach the Emulator.
/// </summary>
internal sealed class EmulatorHost : IAsyncDisposable
{
    private readonly EmulatorWebApplicationFactory _factory;
    private readonly string _databasePath;

    private EmulatorHost(EmulatorWebApplicationFactory factory, string databasePath)
    {
        _factory = factory;
        _databasePath = databasePath;
    }

    public string BaseUrl => _factory.ClientOptions.BaseAddress.ToString().TrimEnd('/');

    public static EmulatorHost Start(ScenarioHttpMessageHandler handler)
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"tgbot-e2e-{Guid.NewGuid():N}.db");
        var factory = new EmulatorWebApplicationFactory(handler, databasePath);
        factory.StartServer();

        return new EmulatorHost(factory, databasePath);
    }

    public HttpClient CreateClient() => _factory.CreateClient();

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        DeleteDatabase();
    }

    private void DeleteDatabase()
    {
        // The host is disposed, but SQLite may still hold the file handle through its
        // connection pool. Clearing the pool releases it. Deletion is best-effort
        // because a leftover temp file must not fail the test.
        SqliteConnection.ClearAllPools();

        foreach (var suffix in new[] { string.Empty, "-shm", "-wal" })
        {
            TryDelete(_databasePath + suffix);
        }
    }

    private static void TryDelete(string path)
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }

                return;
            }
            catch (IOException)
            {
                Thread.Sleep(100);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }
}

internal sealed class EmulatorWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly ScenarioHttpMessageHandler _handler;
    private readonly string _databasePath;

    public EmulatorWebApplicationFactory(ScenarioHttpMessageHandler handler, string databasePath)
    {
        _handler = handler;
        _databasePath = databasePath;

        // Kestrel on a dynamic port, so external tools (newman) and the bot can connect.
        UseKestrel(0);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:TgBotSessionContextSQLite"] = $"Data Source={_databasePath}",
                ["Logging:LogLevel:Default"] = "Warning",
                ["Logging:LogLevel:Microsoft.AspNetCore"] = "Warning",
            });
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IHttpClientFactory>();
            services.AddSingleton<IHttpClientFactory>(new ScenarioHttpClientFactory(_handler));
        });
    }
}
