using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace TgBotApiEmulator.Tests.EndToEnd.Scenario;

/// <summary>
/// A test-only <see cref="HttpMessageHandler"/> that plays back a recorded scenario
/// instead of talking to the real Telegram servers. It asserts that the bot sends the
/// expected requests, in order, and returns the recorded responses.
/// </summary>
internal sealed class ScenarioHttpMessageHandler : HttpMessageHandler
{
    private static readonly HashSet<string> s_ignoredBodyFields = new(StringComparer.Ordinal)
    {
        // The exact set of allowed updates is Telegram.Bot boilerplate and is not part
        // of the behaviour under test.
        "allowed_updates",
    };

    private readonly IReadOnlyList<ScenarioExchange> _exchanges;
    private readonly Lock _gate = new();
    private readonly List<ObservedRequest> _observed = [];
    private readonly TaskCompletionSource _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _cursor;

    public ScenarioHttpMessageHandler(IReadOnlyList<ScenarioExchange> exchanges)
    {
        _exchanges = exchanges;
    }

    /// <summary>
    /// Completes when every recorded exchange has been consumed. Faults if the bot
    /// deviates from the recorded request sequence.
    /// </summary>
    public Task Completion => _completion.Task;

    public IReadOnlyList<ObservedRequest> Observed
    {
        get
        {
            lock (_gate)
            {
                return [.. _observed];
            }
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var method = request.RequestUri!.AbsolutePath.Split('/').Last();
        var body = request.Content is null
            ? null
            : await request.Content.ReadAsStringAsync(cancellationToken);

        ScenarioExchange? expected;
        lock (_gate)
        {
            if (_cursor < _exchanges.Count)
            {
                expected = _exchanges[_cursor];
                _cursor++;
                _observed.Add(new ObservedRequest(request.Method.Method, method, body));

                if (_cursor == _exchanges.Count)
                {
                    _completion.TrySetResult();
                }
            }
            else
            {
                expected = null;
            }
        }

        if (expected is null)
        {
            return await BuildFallbackResponseAsync(method, cancellationToken);
        }

        var mismatch = Match(expected, request.Method.Method, method, body);
        if (mismatch is not null)
        {
            _completion.TrySetException(new InvalidOperationException(mismatch));

            return new HttpResponseMessage(HttpStatusCode.InternalServerError)
            {
                Content = new StringContent(mismatch, Encoding.UTF8, "text/plain"),
            };
        }

        return BuildResponse(expected);
    }

    private static string? Match(
        ScenarioExchange expected,
        string verb,
        string method,
        string? body)
    {
        if (!string.Equals(expected.Request.Verb, verb, StringComparison.Ordinal))
        {
            return $"Expected verb '{expected.Request.Verb}' but the bot sent '{verb}' for '{method}'.";
        }

        if (!string.Equals(expected.Request.Method, method, StringComparison.Ordinal))
        {
            return $"Expected method '{expected.Request.Method}' but the bot sent '{method}'.";
        }

        var expectedBody = Normalize(expected.Request.Body);
        var actualBody = Normalize(Parse(body));
        if (!JsonNode.DeepEquals(expectedBody, actualBody))
        {
            return $"Request body mismatch for '{method}'. " +
                $"Expected: {Describe(expectedBody)}. Actual: {Describe(actualBody)}.";
        }

        return null;
    }

    private static JsonNode? Parse(string? body) =>
        string.IsNullOrWhiteSpace(body) ? null : JsonNode.Parse(body);

    private static JsonNode? Normalize(JsonNode? node)
    {
        if (node is not JsonObject jsonObject)
        {
            return node;
        }

        var normalized = new JsonObject();
        foreach (var (key, value) in jsonObject)
        {
            if (s_ignoredBodyFields.Contains(key))
            {
                continue;
            }

            normalized[key] = value?.DeepClone();
        }

        return normalized;
    }

    private static string Describe(JsonNode? node) => node?.ToJsonString() ?? "null";

    private static HttpResponseMessage BuildResponse(ScenarioExchange exchange)
    {
        var json = exchange.Response.Body?.ToJsonString() ?? string.Empty;

        return new HttpResponseMessage((HttpStatusCode)exchange.Response.StatusCode)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }

    private static async Task<HttpResponseMessage> BuildFallbackResponseAsync(
        string method,
        CancellationToken cancellationToken)
    {
        // The scenario is exhausted but the bot keeps polling. A long-polling getUpdates
        // must not spin the CPU, so wait briefly before returning an empty result.
        if (method == "getUpdates")
        {
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"ok\":true,\"result\":[]}", Encoding.UTF8, "application/json"),
            };
        }

        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"ok\":true,\"result\":true}", Encoding.UTF8, "application/json"),
        };
    }
}

internal sealed record ObservedRequest(string Verb, string Method, string? Body);
