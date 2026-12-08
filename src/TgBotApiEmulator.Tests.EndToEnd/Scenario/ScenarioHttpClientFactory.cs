namespace TgBotApiEmulator.Tests.EndToEnd.Scenario;

/// <summary>
/// Returns HTTP clients backed by the scenario playback handler. It replaces the real
/// <see cref="IHttpClientFactory"/> so that <c>RecordingProxyMiddleware</c> never
/// reaches the real Telegram servers.
/// </summary>
internal sealed class ScenarioHttpClientFactory : IHttpClientFactory
{
    private readonly HttpClient _client;

    public ScenarioHttpClientFactory(HttpMessageHandler handler)
    {
        _client = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
    }

    public HttpClient CreateClient(string name) => _client;
}
