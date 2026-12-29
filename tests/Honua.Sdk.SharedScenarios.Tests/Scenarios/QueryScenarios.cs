using Honua.Sdk.SharedScenarios.Tests.Reading;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Scenarios;

/// <summary>Counts, windows, filters, large filters and discovery.</summary>
internal static class QueryScenarios
{
    private const string FilteredCategory = "group-3";

    public static async Task CountAndAggregateAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        const int layer = ConformanceLayers.Points50K;
        var reader = run.Reader;
        var filter = reader.Equal("category", FilteredCategory);
        await run.StepAsync("count", async () =>
        {
            run.Observations["count"] = await reader.CountAsync(layer, null, cancellationToken).ConfigureAwait(false);
            run.Observations["filteredCount"] = await reader.CountAsync(layer, filter, cancellationToken).ConfigureAwait(false);
        }).ConfigureAwait(false);
        await run.StepAsync("sum", async () => run.Observations["amountSum"] =
            (await reader.TotalAsync(layer, null, cancellationToken).ConfigureAwait(false)).AmountSum).ConfigureAwait(false);
        await run.StepAsync("filtered sum", async () => run.Observations["filteredAmountSum"] =
            (await reader.TotalAsync(layer, filter, cancellationToken).ConfigureAwait(false)).AmountSum).ConfigureAwait(false);
        await run.StepAsync("sum by category", async () =>
        {
            var totals = await reader.TotalsByCategoryAsync(layer, cancellationToken).ConfigureAwait(false);
            run.Observations["groups"] = totals
                .Select(total => new { category = total.Category, count = total.Count, amountSum = total.AmountSum })
                .ToArray();
        }).ConfigureAwait(false);
    }

    public static async Task ReadWindowsAndEmptySelectionsAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        var order = run.Reader.ObjectIdOrder;
        await run.StepAsync("window", async () => run.Observations["windowIds"] =
            (await ReadAsync(run, new SourceQuery { OrderBy = order, Offset = 10, Limit = 5 }, cancellationToken).ConfigureAwait(false)).Ids)
            .ConfigureAwait(false);
        await run.StepAsync("limit 0", async () => run.Observations["limitZeroRowCount"] =
            (await ReadAsync(run, new SourceQuery { Limit = 0 }, cancellationToken).ConfigureAwait(false)).Ids.Count)
            .ConfigureAwait(false);
        await run.StepAsync("empty id list", async () => run.Observations["emptyListRowCount"] =
            (await ReadAsync(run, new SourceQuery { Ids = [] }, cancellationToken).ConfigureAwait(false)).Ids.Count)
            .ConfigureAwait(false);
        await run.StepAsync("empty delete", () => DeleteNothingAsync(run, cancellationToken)).ConfigureAwait(false);
        await run.StepAsync("edit requests", async () =>
        {
            var requests = await run.Traffic.FirstOriginAsync(cancellationToken).ConfigureAwait(false);
            run.Observations["editRequestCount"] = requests.Count(request => request.IsEdit);
            run.Observations["editableRowCount"] = await run.Environment.Truth
                .CountAsync(ConformanceLayers.Editable, "1=1", cancellationToken)
                .ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    public static async Task KeepFiltersAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        var category = run.Reader.Equal("category", FilteredCategory);
        var selection = run.Environment.Expected("queries.group3Selection.selectedIds").EnumerateArray()
            .Select(id => id.GetInt64()).ToArray();
        await run.StepAsync("selection", async () => run.Observations["selectedIds"] =
            (await ReadAsync(run, new SourceQuery { Where = category, Ids = selection }, cancellationToken).ConfigureAwait(false))
                .Ids.Order().ToArray()).ConfigureAwait(false);
        await run.StepAsync("cleared selection", async () => run.Observations["clearedIdsSha256"] =
            (await ReadAsync(run, new SourceQuery { Where = category }, cancellationToken).ConfigureAwait(false)).IdsHash)
            .ConfigureAwait(false);
        var view = Box(run.Environment.Expected("queries.group3InView.bbox"));
        await run.StepAsync("moved view", async () => run.Observations["viewIdsSha256"] =
            (await ReadAsync(run, new SourceQuery { Where = category, Bbox = view }, cancellationToken).ConfigureAwait(false)).IdsHash)
            .ConfigureAwait(false);
        await run.StepAsync("filtered layer", () => ReadFilteredLayerAsync(run, cancellationToken)).ConfigureAwait(false);
        await run.StepAsync("filtered delete", () => DeleteClosedRowsAsync(run, cancellationToken)).ConfigureAwait(false);
    }

    public static async Task ReadWithLargeFiltersAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        var untypedErrors = 0;
        var first = run.Environment.Expected("queries.everyTenthId.firstId").GetInt64();
        var step = run.Environment.Expected("queries.everyTenthId.step").GetInt64();
        var ids = Enumerable.Range(0, 5000).Select(position => first + (position * step)).ToArray();
        await run.StepAsync("polygon", () => SelectAsync(
            "polygon", run.Reader.Intersecting(run.Environment.Expected("queries.polygon1200.geometry")))).ConfigureAwait(false);
        await run.StepAsync("id list", () => SelectAsync("idList", new SourceQuery { Ids = ids })).ConfigureAwait(false);
        run.Observations["untypedErrorCount"] = untypedErrors;

        async Task SelectAsync(string name, SourceQuery query)
        {
            try
            {
                var rows = await ReadAsync(run, query, cancellationToken).ConfigureAwait(false);
                run.Observations[$"{name}Count"] = rows.Ids.Count;
                run.Observations[$"{name}IdsSha256"] = rows.IdsHash;
            }
            catch (Exception exception) when (exception is not HonuaException)
            {
                untypedErrors++;
                throw;
            }
        }
    }

    public static async Task DiscoverWithoutCredentialsAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        var reader = run.Connect(new ClientSettings()).ReaderFor(run.Case.Transport);
        await run.StepAsync("list layers", async () =>
        {
            var layers = await reader.ListLayersAsync(cancellationToken).ConfigureAwait(false);
            run.Observations["layers"] = layers.OrderBy(layer => layer.Id)
                .Select(layer => new { id = layer.Id, name = layer.Name }).ToArray();
        }).ConfigureAwait(false);
        await run.StepAsync("open a missing layer", async () =>
        {
            var error = await Record.ExceptionAsync(() => reader.OpenByNameAsync("no_such_layer", cancellationToken)).ConfigureAwait(false);
            run.Observations["missingLayerTypedError"] = error is HonuaException;
            if (error is MissingSdkCapabilityException)
            {
                throw error;
            }
        }).ConfigureAwait(false);
    }

    internal static FeatureBoundingBox Box(JsonElement corners) => new()
    {
        MinX = corners[0].GetDouble(),
        MinY = corners[1].GetDouble(),
        MaxX = corners[2].GetDouble(),
        MaxY = corners[3].GetDouble()
    };

    private static async Task<Rows> ReadAsync(ScenarioRun run, SourceQuery query, CancellationToken cancellationToken)
        => Rows.Of(await run.Reader.CollectAsync(ConformanceLayers.Points50K, query, cancellationToken).ConfigureAwait(false));

    private static async Task DeleteNothingAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        var request = new FeatureEditRequest { DeleteObjectIds = [], RollbackOnFailure = false };
        var refusal = await Record
            .ExceptionAsync(() => run.Reader.EditAsync(ConformanceLayers.Editable, request, cancellationToken))
            .ConfigureAwait(false);
        if (refusal is not (null or ArgumentException))
        {
            throw refusal;
        }
    }

    private static async Task ReadFilteredLayerAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        const int layer = ConformanceLayers.PointsFiltered;
        var visible = await run.Reader.CollectAsync(layer, new SourceQuery(), cancellationToken).ConfigureAwait(false);
        run.Observations["visibleIdsSha256"] = Rows.Of(visible).IdsHash;
        var hiddenId = run.Environment.Expected("layers.points_filtered.hiddenSampleId").GetInt64();
        var hidden = await run.Reader
            .CollectAsync(layer, new SourceQuery { Ids = [hiddenId] }, cancellationToken)
            .ConfigureAwait(false);
        run.Observations["hiddenRowCount"] = hidden.Features.Count;
    }

    private static async Task DeleteClosedRowsAsync(ScenarioRun run, CancellationToken cancellationToken)
    {
        const int layer = ConformanceLayers.Editable;
        var closed = await run.Reader
            .CollectAsync(layer, new SourceQuery { Where = run.Reader.Equal("status", "closed") }, cancellationToken)
            .ConfigureAwait(false);
        var request = new FeatureEditRequest { DeleteObjectIds = Rows.Of(closed).Ids, RollbackOnFailure = false };
        var receipt = await run.Reader.EditAsync(layer, request, cancellationToken).ConfigureAwait(false);
        run.Observations["deletedCount"] = receipt.DeleteResults.Count(result => result.Succeeded);
        var remaining = await run.Reader.CollectAsync(layer, new SourceQuery(), cancellationToken).ConfigureAwait(false);
        run.Observations["remainingIdsSha256"] = Rows.Of(remaining).IdsHash;
    }
}
