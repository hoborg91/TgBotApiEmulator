namespace TgBotApiEmulator.Application.Postman;

public interface IEndpointRegistry
{
    RouteEndpoint GetAssertBotShouldSendMessage();
    RouteEndpoint GetAssertBotShouldSetMessageReaction();
    RouteEndpoint GetEmulatorMessage();
    RouteEndpoint GetEmulatorSetMessageReaction();
    RouteEndpoint GetTestRunBegin();
    RouteEndpoint GetTestRunEnd();
}

internal sealed class EndpointRegistry(
    IEnumerable<EndpointDataSource> endpointDataSources) : IEndpointRegistry
{
    private readonly Lazy<RouteEndpoint> _emulatorMessage = new(() =>
        endpointDataSources.GetByControllerAndAction("Emulator", "Message"));

    private readonly Lazy<RouteEndpoint> _emulatorSetMessageReaction = new(() =>
        endpointDataSources.GetByControllerAndAction("Emulator", "SetMessageReaction"));

    private readonly Lazy<RouteEndpoint> _assertBotShouldSendMessage = new(() =>
        endpointDataSources.GetByControllerAndAction("Assert", "WaitForMessageFromBot"));

    private readonly Lazy<RouteEndpoint> _assertBotShouldSetMessageReaction = new(() =>
        endpointDataSources.GetByControllerAndAction("Assert", "WaitForMessageReactionFromBot"));

    private readonly Lazy<RouteEndpoint> _testRunBegin = new(() =>
        endpointDataSources.GetByControllerAndAction("Test", "BeginTestRun"));

    private readonly Lazy<RouteEndpoint> _testRunEnd = new(() =>
        endpointDataSources.GetByControllerAndAction("Test", "EndTestRun"));

    public RouteEndpoint GetAssertBotShouldSendMessage() => _assertBotShouldSendMessage.Value;

    public RouteEndpoint GetAssertBotShouldSetMessageReaction() => _assertBotShouldSetMessageReaction.Value;

    public RouteEndpoint GetEmulatorMessage() => _emulatorMessage.Value;

    public RouteEndpoint GetEmulatorSetMessageReaction() => _emulatorSetMessageReaction.Value;

    public RouteEndpoint GetTestRunBegin() => _testRunBegin.Value;

    public RouteEndpoint GetTestRunEnd() => _testRunEnd.Value;
}

internal static class EndpointDataSourceExtensions
{
    public static RouteEndpoint GetByControllerAndAction(
        this IEnumerable<EndpointDataSource> endpointDataSources,
        string controllerName,
        string actionName)
    {
        var endpoints = endpointDataSources.SelectMany(es => es.Endpoints)
            .OfType<RouteEndpoint>()
            .ToList();

        return endpoints.Single(e =>
        {
            var descriptor = e.Metadata.OfType<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>().SingleOrDefault();
            return descriptor != null &&
                descriptor.ControllerName == controllerName &&
                descriptor.ActionName == actionName;
        });
    }
}
