using System.Runtime.CompilerServices;
using Honua.Sdk.Arrow;
using Honua.Sdk.Geometry;
using Honua.Sdk.OgcFeatures.Models;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.SharedScenarios.Tests.Reading;

internal sealed class OgcFeaturesReader(ClientSet clients) : SourceReader
{
    public override string ObjectIdOrder => "objectid";

    protected override IHonuaSource Open(int layer) => clients.Sources.Collection(CollectionId(layer));

    public override async IAsyncEnumerable<FeatureQueryResult> StreamAsync(
        int layer, PagedQuery query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var parameters = new OgcItemsParams { Sortby = query.OrderBy, Limit = query.PageSize };
        var pages = clients.OgcFeatures.GetItemsPagesAsync(CollectionId(layer), parameters, cancellationToken);
        await foreach (var page in pages.ConfigureAwait(false))
        {
            yield return ToResult(page);
        }
    }

    public override IAsyncEnumerable<long> TableIdsAsync(int layer, CancellationToken cancellationToken)
        => ArrowIds.ReadAsync(clients.OgcFeatures.GetItemsArrowBatchesAsync(CollectionId(layer), cancellationToken));

    public override async Task<long> CountAsync(int layer, string? where, CancellationToken cancellationToken)
        => (await Open(layer)
            .QueryAsync(new SourceQuery { Where = where, Limit = 1 }, cancellationToken)
            .ConfigureAwait(false)).NumberMatched ?? throw new InvalidOperationException("The result has no count.");

    public override NtsGeometry ReadGeometry(JsonElement geometry) => GeoJsonGeometryConverter.ReadGeometry(geometry);

    public override SourceQuery Intersecting(JsonElement polygon)
        => new() { Where = $"S_INTERSECTS(geometry, {WellKnownText.Of(polygon)})", FilterLanguage = FeatureFilterLanguage.Cql2Text };

    public override async Task<IReadOnlyList<LayerName>> ListLayersAsync(CancellationToken cancellationToken)
        => (await clients.OgcFeatures.ListCollectionsAsync(cancellationToken).ConfigureAwait(false))
            .Select(collection => new LayerName(long.Parse(collection.Id, CultureInfo.InvariantCulture), collection.Title ?? ""))
            .ToArray();

    public override Task OpenByNameAsync(string layerName, CancellationToken cancellationToken)
        => clients.OgcFeatures.GetCollectionAsync(layerName, cancellationToken);

    public override async Task<Stream?> DownloadAsync(int layer, string? where, CancellationToken cancellationToken)
        => await clients.OgcFeatures
            .GetItemsStreamAsync(
                CollectionId(layer), new OgcItemsParams { Filter = where, Format = OgcFeaturesFormat.GeoJson }, cancellationToken)
            .ConfigureAwait(false);

    public override FeatureEditRequest Setting(long objectId, string field, string value) => new()
    {
        RollbackOnFailure = false,
        Patches =
        [
            new FeatureEditPatch
            {
                ObjectId = objectId,
                Patch = Json.From(new { properties = Json.Fields((field, value)) })
            }
        ]
    };

    private static string CollectionId(int layer) => layer.ToString(CultureInfo.InvariantCulture);

    private static FeatureQueryResult ToResult(OgcFeatureCollection page) => new()
    {
        Features = (page.Features ?? []).Select(feature => new FeatureRecord
        {
            Id = Json.NumberText(feature.Id!.Value),
            Attributes = feature.Properties ?? [],
            Geometry = feature.Geometry
        }).ToArray(),
        HasMoreResults = page.Links?.Any(link => link.Rel == "next") ?? false
    };
}

internal static class WellKnownText
{
    public static string Of(JsonElement geoJson) => GeoJsonGeometryConverter.ReadGeometry(geoJson).AsText();
}
