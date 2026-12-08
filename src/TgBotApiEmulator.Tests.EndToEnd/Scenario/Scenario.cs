using System.Text.Json.Nodes;

namespace TgBotApiEmulator.Tests.EndToEnd.Scenario;

/// <summary>
/// A recorded request/response script for <c>RecordingProxyMiddleware</c>. Each
/// exchange pins one bot request and the Telegram response that followed it.
/// </summary>
internal sealed class Scenario
{
    public string Name { get; set; } = string.Empty;

    public string? Comment { get; set; }

    public List<ScenarioExchange> Exchanges { get; set; } = [];
}

internal sealed class ScenarioExchange
{
    public ScenarioRequest Request { get; set; } = new();

    public ScenarioResponse Response { get; set; } = new();
}

internal sealed class ScenarioRequest
{
    public string Verb { get; set; } = string.Empty;

    public string Method { get; set; } = string.Empty;

    /// <summary>
    /// Headers are kept for documentation only. They are never asserted because the
    /// raw recording contains corrupted/redacted values.
    /// </summary>
    public Dictionary<string, string> Headers { get; set; } = new();

    public JsonNode? Body { get; set; }
}

internal sealed class ScenarioResponse
{
    public int StatusCode { get; set; }

    public JsonNode? Body { get; set; }
}
