using System.Runtime.CompilerServices;
using Honua.Sdk.Geometry;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.OData.Models;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.SharedScenarios.Tests.Reading;

/// <summary>Reads and edits with the OData client, which has no provider-neutral source.</summary>
internal sealed class ODataReader(ClientSet clients) : LayerReader
{
    private const string Features = "Features";

    public override string ObjectIdOrder => "ObjectId";

    public override string Equal(string field, object value)
        => value is string text ? $"{field} eq '{text}'" : string.Create(CultureInfo.InvariantCulture, $"{field} eq {value}");

    public override async Task<FeatureQueryResult> CollectAsync(int layer, SourceQuery query, CancellationToken cancellationToken)
    {
        var rows = new List<FeatureRecord>();
        var hasMore = false;
        string? crs = null;
        await foreach (var page in StreamAsync(layer, query, cancellationToken).ConfigureAwait(false))
        {
            rows.AddRange(page.Features);
            hasMore = page.HasMoreResults;
            crs ??= page.Crs;
        }

        return new FeatureQueryResult { Features = rows, HasMoreResults = hasMore, Crs = crs };
    }

    public override async IAsyncEnumerable<FeatureQueryResult> StreamAsync(
        int layer, SourceQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var page in clients.OData.QueryPagesAsync(Features, Options(layer, query), cancellationToken).ConfigureAwait(false))
        {
            yield return ToResult(page);
        }
    }

    public override IAsyncEnumerable<FeatureQueryResult> StreamAsync(
        int layer, PagedQuery query, CancellationToken cancellationToken)
        => Windows.ReadAsync(
            query.PageSize,
            async (offset, count, token) =>
            {
                var window = new SourceQuery { OrderBy = query.OrderBy ?? ObjectIdOrder, Offset = offset, Limit = count };
                var page = await clients.OData.QueryEntitiesAsync(Features, Options(layer, window), token).ConfigureAwait(false);
                return ToResult(page) with { HasMoreResults = page.NextLink is not null || page.Entities.Count == count };
            },
            cancellationToken);

    public override Task<long> CountAsync(int layer, string? where, CancellationToken cancellationToken)
        => clients.OData.GetCountAsync(Features, new ODataQueryOptions { Filter = Filter(layer, where) }, cancellationToken);

    public override async Task<LayerTotals> TotalAsync(int layer, string? where, CancellationToken cancellationToken)
    {
        var rows = await AggregateAsync(
            new ODataQueryOptions { Filter = Filter(layer, where), Apply = $"aggregate({Totals})" }, cancellationToken).ConfigureAwait(false);
        return ToTotals(rows.Single());
    }

    public override async Task<IReadOnlyList<CategoryTotal>> TotalsByCategoryAsync(
        int layer, CancellationToken cancellationToken)
    {
        var options = new ODataQueryOptions
        {
            Filter = Filter(layer, where: null),
            Apply = $"groupby((category),aggregate({Totals}))",
            OrderBy = ["category"]
        };
        var rows = await AggregateAsync(options, cancellationToken).ConfigureAwait(false);
        return rows.Select(row => GeoServicesReader.ToCategoryTotal(row.GetProperty("category"), ToTotals(row))).ToArray();
    }

    public override NtsGeometry ReadGeometry(JsonElement geometry) => GeoJsonGeometryConverter.ReadGeometry(geometry);

    public override SourceQuery Intersecting(JsonElement polygon)
        => new() { Where = $"geo.intersects(Geometry,geography'SRID=4326;{WellKnownText.Of(polygon)}')" };

    public override async Task<IReadOnlyList<LayerName>> ListLayersAsync(CancellationToken cancellationToken)
        => (await clients.OData.QueryEntitiesAsync("Layers", cancellationToken: cancellationToken).ConfigureAwait(false)).Entities
            .Select(layer => new LayerName(layer.GetProperty("Id").GetInt64(), layer.GetProperty("Name").GetString()!))
            .ToArray();

    /// <summary>Sends one call for each edit, because the OData client has no batch.</summary>
    public override async Task<FeatureEditResponse> EditAsync(
        int layer, FeatureEditRequest request, CancellationToken cancellationToken)
    {
        var client = clients.OData;
        var adds = await OutcomesAsync(request.Adds, _ => null, add => client.CreateEntityAsync(
            Features, new ODataEntityWriteRequest { Payload = Entity(layer, add) }, cancellationToken)).ConfigureAwait(false);
        var updates = await OutcomesAsync(request.Updates, update => update.ObjectId, update => client.PatchEntityAsync(
            ODataEntityKey.ForFeature(layer, update.ObjectId!.Value),
            new ODataEntityWriteRequest { Payload = Json.From(update.Attributes) },
            cancellationToken)).ConfigureAwait(false);
        var deletes = await OutcomesAsync(request.DeleteObjectIds, id => id, id => client.DeleteEntityAsync(
            ODataEntityKey.ForFeature(layer, id), cancellationToken: cancellationToken)).ConfigureAwait(false);
        return new FeatureEditResponse { AddResults = adds, UpdateResults = updates, DeleteResults = deletes };
    }

    private const string Totals = "amount with sum as amount_sum,$count as row_count";

    private static ODataQueryOptions Options(int layer, SourceQuery query)
    {
        if (query.TimeFilter is not null)
        {
            throw Missing("a time filter");
        }

        return new ODataQueryOptions
        {
            Filter = string.Join(" and ", Conditions(layer, query)),
            OrderBy = query.OrderBy is null ? null : [query.OrderBy],
            Top = query.Limit,
            Skip = query.Offset,
            OutputCrs = query.OutputCrs
        };
    }

    private static IEnumerable<string> Conditions(int layer, SourceQuery query)
    {
        yield return Filter(layer, query.Where);
        if (query.Ids is not null)
        {
            yield return $"ObjectId in ({string.Join(',', query.Ids)})";
        }

        if (query.Bbox is { } box)
        {
            var corners = string.Create(
                CultureInfo.InvariantCulture,
                $"{box.MinX} {box.MinY},{box.MaxX} {box.MinY},{box.MaxX} {box.MaxY},{box.MinX} {box.MaxY},{box.MinX} {box.MinY}");
            yield return $"geo.intersects(Geometry,geography'SRID=4326;POLYGON(({corners}))')";
        }
    }

    private static string Filter(int layer, string? where) => $"LayerId eq {layer}" + (where is null ? "" : $" and {where}");

    private async Task<IReadOnlyList<JsonElement>> AggregateAsync(ODataQueryOptions options, CancellationToken cancellationToken)
        => (await clients.OData.QueryEntitiesAsync(Features, options, cancellationToken).ConfigureAwait(false)).Entities;

    private static LayerTotals ToTotals(JsonElement row)
        => new(row.GetProperty("row_count").GetInt64(), row.GetProperty("amount_sum").GetInt64());

    private static FeatureQueryResult ToResult(ODataEntityPage page) => new()
    {
        Features = page.Entities.Select(ToRecord).ToArray(),
        HasMoreResults = page.HasMoreResults,
        Crs = page.Crs
    };

    private static FeatureRecord ToRecord(JsonElement entity) => new()
    {
        Id = Json.NumberText(entity.GetProperty("ObjectId")),
        Attributes = entity.EnumerateObject()
            .Where(property => property.Name != "Geometry" && !property.Name.Contains('@', StringComparison.Ordinal))
            .ToDictionary(property => property.Name, property => property.Value),
        Geometry = entity.TryGetProperty("Geometry", out var geometry) ? geometry : null
    };

    private static JsonElement Entity(int layer, FeatureEditFeature feature)
        => Json.From(new Dictionary<string, JsonElement>(feature.Attributes)
        {
            ["LayerId"] = Json.From(layer),
            ["Geometry"] = feature.Geometry ?? Json.From<object?>(null)
        });

    private static async Task<IReadOnlyList<FeatureEditResult>> OutcomesAsync<T>(
        IReadOnlyList<T> edits, Func<T, long?> idOf, Func<T, Task> send)
    {
        var outcomes = new List<FeatureEditResult>(edits.Count);
        foreach (var edit in edits)
        {
            try
            {
                await send(edit).ConfigureAwait(false);
                outcomes.Add(new FeatureEditResult { ObjectId = idOf(edit), Succeeded = true });
            }
            catch (HonuaODataException exception)
            {
                outcomes.Add(new FeatureEditResult
                {
                    ObjectId = idOf(edit),
                    Error = new FeatureEditError
                    {
                        Code = (int?)exception.StatusCode,
                        Message = exception.Message,
                        CommitUnknown = exception.WriteMayHaveCommitted
                    }
                });
            }
        }

        return outcomes;
    }
}
