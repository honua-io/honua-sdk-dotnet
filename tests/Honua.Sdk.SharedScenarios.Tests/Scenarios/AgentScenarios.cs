using Honua.Sdk.AI;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Scenarios;

/// <summary>A layer query through the tools that the SDK gives to an agent.</summary>
internal static class AgentScenarios
{
    private const string QueryTool = "honua_query_features";

    public static async Task KeepColumnsAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients
        {
            TargetOrigin = run.Environment.Proxy,
            FeatureServerClient = run.Clients.FeatureServer
        }, new HonuaAgentToolkitOptions { Policy = new HonuaAgentSafetyPolicy { AllowPrivateNetworks = true } });
        await run.StepAsync("query", async () =>
        {
            var result = await toolkit.InvokeAsync(QueryTool, Arguments(), cancellationToken).ConfigureAwait(false);
            if (!result.Ok)
            {
                throw new InvalidOperationException($"The tool failed: {result.Error}");
            }

            run.Observations["columns"] = result.Data!.Value.GetProperty("features")[0].GetProperty("attributes")
                .EnumerateObject()
                .Select(column => column.Name)
                .Order(StringComparer.Ordinal)
                .ToArray();
        }).ConfigureAwait(false);
        await run.StepAsync("undeclared argument", async () =>
        {
            await run.Traffic.StartAfreshAsync(cancellationToken).ConfigureAwait(false);
            var arguments = new Dictionary<string, JsonElement>(Arguments()) { ["no_such_argument"] = Json.From(true) };
            var result = await toolkit.InvokeAsync(QueryTool, arguments, cancellationToken).ConfigureAwait(false);
            var requests = await run.Traffic.FirstOriginAsync(cancellationToken).ConfigureAwait(false);
            run.Observations["unknownArgumentRefused"] = !result.Ok && requests.Count == 0;
        }).ConfigureAwait(false);
    }

    private static IReadOnlyDictionary<string, JsonElement> Arguments()
        => Json.Fields(("service_id", ConformanceLayers.Service), ("layer_id", ConformanceLayers.Edge));
}
