using System.Runtime.CompilerServices;
using Honua.Sdk.Arrow;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.Geometry;
using Honua.Sdk.SharedScenarios.Tests.Suite;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.SharedScenarios.Tests.Reading;

internal sealed class GeoServicesReader(ClientSet clients) : SourceReader
{
    public override string ObjectIdOrder => "objectid";

    protected override IHonuaSource Open(int layer)
        => clients.Sources.Layer(ConformanceLayers.Service, layer, FeatureProtocolIds.GeoServicesFeatureService);

    public override async IAsyncEnumerable<FeatureQueryResult> StreamAsync(
        int layer, PagedQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var parameters = new FeatureServerQueryParams { OrderByFields = query.OrderBy, ResultRecordCount = query.PageSize };
        var pages = clients.FeatureServer.QueryPagesAsync(ConformanceLayers.Service, layer, parameters, cancellationToken);
        await foreach (var page in pages.ConfigureAwait(false))
        {
            yield return ToResult(page);
        }
    }

    public override IAsyncEnumerable<long> TableIdsAsync(int layer, CancellationToken cancellationToken)
        => ArrowIds.ReadAsync(
            clients.FeatureServer.QueryArrowBatchesAsync(ConformanceLayers.Service, layer, cancellationToken));

    public override async Task<long> CountAsync(int layer, string? where, CancellationToken cancellationToken)
        => (await Open(layer)
            .QueryAsync(new SourceQuery { Where = where, ReturnCountOnly = true }, cancellationToken)
            .ConfigureAwait(false)).NumberMatched ?? throw new InvalidOperationException("The result has no count.");

    public override async Task<LayerTotals> TotalAsync(int layer, string? where, CancellationToken cancellationToken)
    {
        var rows = await AggregateAsync(layer, new SourceQuery { Where = where }, cancellationToken).ConfigureAwait(false);
        return Totals(rows.Single());
    }

    public override async Task<IReadOnlyList<CategoryTotal>> TotalsByCategoryAsync(
        int layer, CancellationToken cancellationToken)
    {
        var query = new SourceQuery { GroupBy = ["category"], OrderBy = "category" };
        var rows = await AggregateAsync(layer, query, cancellationToken).ConfigureAwait(false);
        return rows.Select(row => ToCategoryTotal(row.GetValueOrDefault("category"), Totals(row))).ToArray();
    }

    public override NtsGeometry ReadGeometry(JsonElement geometry) => GeoServicesGeometryConverter.ReadGeometry(geometry);

    public override SourceQuery Intersecting(JsonElement polygon) => RingFilter(polygon);

    public override async Task<IReadOnlyList<LayerName>> ListLayersAsync(CancellationToken cancellationToken)
    {
        var service = await clients.FeatureServer
            .GetServiceInfoAsync(ConformanceLayers.Service, cancellationToken)
            .ConfigureAwait(false);
        return (service.Layers ?? []).Select(layer => new LayerName(layer.Id, layer.Name)).ToArray();
    }

    public override async Task<Stream?> DownloadAsync(int layer, string? where, CancellationToken cancellationToken)
    {
        IHonuaFeatureServerClient client = clients.FeatureServer;
        var query = new FeatureServerQueryParams { Where = where, Format = FeatureServerFormat.GeoJson };
        return await client.QueryStreamAsync(ConformanceLayers.Service, layer, query, cancellationToken).ConfigureAwait(false);
    }

    internal static SourceQuery RingFilter(JsonElement polygon) => new()
    {
        SpatialFilter = new FeatureSpatialFilter
        {
            Geometry = Json.From(new
            {
                rings = polygon.GetProperty("coordinates"),
                spatialReference = new { wkid = 4326 }
            }),
            GeometryType = FeatureSpatialGeometryType.Polygon,
            Crs = "EPSG:4326"
        }
    };

    internal static CategoryTotal ToCategoryTotal(JsonElement category, LayerTotals totals)
        => new(category.GetString()!, totals.Count, totals.AmountSum);

    private async Task<IReadOnlyList<IReadOnlyDictionary<string, JsonElement>>> AggregateAsync(
        int layer, SourceQuery query, CancellationToken cancellationToken)
    {
        var aggregate = query with
        {
            IncludeGeometry = false,
            OutStatistics =
            [
                new FeatureQueryStatistic { OnField = "objectid", StatisticType = FeatureStatisticType.Count, OutField = "row_count" },
                new FeatureQueryStatistic { OnField = "amount", StatisticType = FeatureStatisticType.Sum, OutField = "amount_sum" }
            ]
        };
        var result = await Open(layer).QueryAsync(aggregate, cancellationToken).ConfigureAwait(false);
        return result.Features.Select(feature => feature.Attributes).ToArray();
    }

    private static LayerTotals Totals(IReadOnlyDictionary<string, JsonElement> row)
        => new(WholeNumber(row["row_count"]), WholeNumber(row["amount_sum"]));

    private static long WholeNumber(JsonElement value)
        => (long)decimal.Parse(Json.NumberText(value), NumberStyles.Float, CultureInfo.InvariantCulture);

    private static FeatureQueryResult ToResult(FeatureServerQueryResponse page) => new()
    {
        Features = (page.Features ?? []).Select(feature => new FeatureRecord
        {
            Id = Json.NumberText(feature.Attributes![page.ObjectIdFieldName!]),
            Attributes = feature.Attributes!,
            Geometry = feature.Geometry
        }).ToArray(),
        HasMoreResults = page.ExceededTransferLimit
    };
}
