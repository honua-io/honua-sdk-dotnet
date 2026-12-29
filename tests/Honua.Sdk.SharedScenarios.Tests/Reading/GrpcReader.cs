using Honua.Sdk.Geometry;
using Honua.Sdk.Grpc.Models;
using Honua.Sdk.SharedScenarios.Tests.Suite;
using GrpcQuery = Honua.Sdk.Grpc.Models.QueryFeaturesRequest;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.SharedScenarios.Tests.Reading;

internal sealed class GrpcReader(ClientSet clients) : SourceReader
{
    public override string ObjectIdOrder => "objectid";

    protected override IHonuaSource Open(int layer)
        => clients.Sources.Layer(ConformanceLayers.Service, layer, FeatureProtocolIds.Grpc);

    public override IAsyncEnumerable<FeatureQueryResult> StreamAsync(
        int layer, PagedQuery query, CancellationToken cancellationToken)
        => Windows.ReadAsync(
            query.PageSize,
            (offset, count, token) => Open(layer).QueryAsync(
                new SourceQuery { OrderBy = query.OrderBy ?? ObjectIdOrder, Offset = offset, Limit = count }, token),
            cancellationToken);

    public override async Task<long> CountAsync(int layer, string? where, CancellationToken cancellationToken)
        => (await Open(layer)
            .QueryAsync(new SourceQuery { Where = where, ReturnCountOnly = true }, cancellationToken)
            .ConfigureAwait(false)).NumberMatched ?? throw new InvalidOperationException("The result has no count.");

    public override async Task<LayerTotals> TotalAsync(int layer, string? where, CancellationToken cancellationToken)
    {
        var rows = await AggregateAsync(Request(layer) with { Where = where }, cancellationToken).ConfigureAwait(false);
        return Totals(rows.Single());
    }

    public override async Task<IReadOnlyList<CategoryTotal>> TotalsByCategoryAsync(
        int layer, CancellationToken cancellationToken)
    {
        var request = Request(layer) with { GroupBy = ["category"], OrderBy = "category" };
        var rows = await AggregateAsync(request, cancellationToken).ConfigureAwait(false);
        return rows.Select(row => GeoServicesReader.ToCategoryTotal(Json.From(row["category"]), Totals(row))).ToArray();
    }

    public override NtsGeometry ReadGeometry(JsonElement geometry) => GeoServicesGeometryConverter.ReadGeometry(geometry);

    public override SourceQuery Intersecting(JsonElement polygon) => GeoServicesReader.RingFilter(polygon);

    public override async Task<IReadOnlyList<LayerName>> ListLayersAsync(CancellationToken cancellationToken)
    {
        var request = new DescribeServiceRequest { ServiceId = ConformanceLayers.Service };
        var service = await clients.Grpc.DescribeServiceAsync(request, cancellationToken).ConfigureAwait(false);
        return service.Layers.Select(layer => new LayerName(layer.LayerId, layer.Name)).ToArray();
    }

    private static GrpcQuery Request(int layer)
        => new() { ServiceId = ConformanceLayers.Service, LayerId = layer, IncludeGeometry = false };

    private async Task<IReadOnlyList<IReadOnlyDictionary<string, object?>>> AggregateAsync(
        GrpcQuery request, CancellationToken cancellationToken)
    {
        var aggregate = request with
        {
            OutStatistics =
            [
                new StatisticDefinition { OnStatisticField = "objectid", StatisticType = StatisticType.Count, OutStatisticFieldName = "row_count" },
                new StatisticDefinition { OnStatisticField = "amount", StatisticType = StatisticType.Sum, OutStatisticFieldName = "amount_sum" }
            ]
        };
        var response = await clients.Grpc.QueryFeaturesAsync(aggregate, cancellationToken).ConfigureAwait(false);
        return response.Features.Select(feature => feature.Attributes).ToArray();
    }

    private static LayerTotals Totals(IReadOnlyDictionary<string, object?> row) => new(
        Convert.ToInt64(row["row_count"], CultureInfo.InvariantCulture),
        Convert.ToInt64(row["amount_sum"], CultureInfo.InvariantCulture));
}
