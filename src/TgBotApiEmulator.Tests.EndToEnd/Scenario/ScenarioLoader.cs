using System.Text.Json;

namespace TgBotApiEmulator.Tests.EndToEnd.Scenario;

internal static class ScenarioLoader
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static Scenario Load(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "TestData", $"{name}.json");
        var json = File.ReadAllText(path);

        return JsonSerializer.Deserialize<Scenario>(json, s_options)
            ?? throw new InvalidOperationException($"Scenario '{name}' could not be parsed.");
    }
}
