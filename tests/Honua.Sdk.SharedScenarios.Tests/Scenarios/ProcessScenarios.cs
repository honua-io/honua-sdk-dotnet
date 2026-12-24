using Honua.Sdk.Processes;
using Honua.Sdk.Processes.Models;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Scenarios;

/// <summary>What a process reads when an application names a layer, a part of one or none.</summary>
internal static class ProcessScenarios
{
    private const double BufferMetres = 10;

    public static async Task HonourLayerFilterAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        JsonElement Expected(string name) => run.Environment.Expected($"queries.largeAmounts.{name}");
        var filter = new HonuaLayerSelection { Where = Expected("where").GetString() };
        await run.StepAsync("filtered layer", async () =>
        {
            var ids = await BufferAsync(run, filter, cancellationToken).ConfigureAwait(false);
            run.Observations["rowCount"] = ids.Length;
            run.Observations["idsSha256"] = IdHash.OfNumbers(ids);
        }).ConfigureAwait(false);
        await run.StepAsync("selected rows", async () =>
        {
            var selected = Expected("selectedIds").EnumerateArray().Select(id => id.GetInt64()).ToArray();
            var ids = await BufferAsync(run, filter with { ObjectIds = selected }, cancellationToken).ConfigureAwait(false);
            run.Observations["selectedIds"] = ids.Order().ToArray();
        }).ConfigureAwait(false);
    }

    public static async Task RefuseUnnamedLayerAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        await run.StepAsync("named layer", async () =>
        {
            var layer = HonuaLayerReference.FromCatalogLayer(ConformanceLayers.Points900);
            var results = await run.Clients.Processes.BufferAsync(layer, BufferMetres, cancellationToken).ConfigureAwait(false);
            run.Observations["controlRowCount"] = FeaturesOf(results).Length;
        }).ConfigureAwait(false);
        await run.StepAsync("no layer", async () =>
        {
            var layer = run.Case.Text("naming") == "none"
                ? null
                : HonuaLayerReference.FromCatalogLayer(ConformanceLayers.Missing);
            var rowCount = 0;
            var error = await Record.ExceptionAsync(async () =>
            {
                var results = await run.Clients.Processes.BufferAsync(layer!, BufferMetres, cancellationToken).ConfigureAwait(false);
                rowCount = FeaturesOf(results).Length;
            }).ConfigureAwait(false);
            run.Observations["rowCount"] = rowCount;
            run.Observations["acceptedRunCount"] = await run.Traffic.CountAcceptedRunsAsync(cancellationToken).ConfigureAwait(false);
            run.Observations["refusal"] = error switch
            {
                null => "none",
                HonuaException => "typed-error",
                ArgumentNullException => "argument-error",
                _ => throw error
            };
        }).ConfigureAwait(false);
    }

    private static async Task<long[]> BufferAsync(
        ScenarioRun run, HonuaLayerSelection selection, CancellationToken cancellationToken)
    {
        var layer = HonuaLayerReference.FromCatalogLayer(ConformanceLayers.PointsFiltered, selection);
        var results = await run.Clients.Processes.BufferAsync(layer, BufferMetres, cancellationToken).ConfigureAwait(false);
        return FeaturesOf(results).Select(ObjectIdOf).ToArray();
    }

    private static JsonElement[] FeaturesOf(HonuaProcessResults results)
        => Assert.Single(results.Outputs).Value.GetProperty("value").GetProperty("features").EnumerateArray().ToArray();

    private static long ObjectIdOf(JsonElement feature)
        => feature.GetProperty("properties").GetProperty("objectid").GetInt64();
}
