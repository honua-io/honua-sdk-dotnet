using System.Text.Json;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Models;

namespace Honua.Sdk.ProtocolIntegration.Tests;

[Collection(ProtocolIntegrationCollection.Name)]
[Trait("Category", "ProtocolIntegration")]
public sealed class FeatureFormatProtocolIntegrationTests(ProtocolIntegrationFixture fixture)
{
    private const string LatitudeFirstCrs = "http://www.opengis.net/def/crs/EPSG/0/4326";
    private const double DegreeTolerance = 1e-9;

    private readonly ProtocolIntegrationFixture _fixture = fixture;

    [ProtocolIntegrationFact]
    public async Task OnePointInEpsg4326_IsTheSameLongitudeLatitudeInEveryFormat()
    {
        using var timeout = _fixture.CreateTimeoutScope();
        var expected = await ReadOgcAsync(VectorPayloadFormat.GeoJson, crs: null, timeout.Token).ConfigureAwait(false);
        var others = new Dictionary<string, VectorPayloadFeatureSet>
        {
            ["OGC GeoJSON"] = await ReadOgcAsync(VectorPayloadFormat.GeoJson, LatitudeFirstCrs, timeout.Token).ConfigureAwait(false),
            ["OGC GML"] = await ReadOgcAsync(VectorPayloadFormat.Gml, LatitudeFirstCrs, timeout.Token).ConfigureAwait(false),
            ["WFS GML"] = await _fixture.WfsClient.GetFeaturesVectorAsync(
                new GetFeaturesRequest { TypeNames = _fixture.Options.WfsTypeName, SrsName = "urn:ogc:def:crs:EPSG::4326" },
                VectorPayloadFormat.Gml,
                timeout.Token).ConfigureAwait(false),
        };

        var point = expected.Features.First(feature => feature.Geometry is not null);
        foreach (var (format, result) in others)
        {
            var same = Assert.Single(result.Features, feature => ObjectId(feature) == ObjectId(point)).Geometry!.Coordinate;
            Assert.True(
                Math.Abs(point.Geometry!.Coordinate.X - same.X) <= DegreeTolerance &&
                Math.Abs(point.Geometry.Coordinate.Y - same.Y) <= DegreeTolerance,
                $"{format} gave {same} instead of {point.Geometry.Coordinate}.");
        }
    }

    [ProtocolIntegrationFact]
    public async Task OgcGmlAttributes_EqualTheGeoJsonAttributes()
    {
        using var timeout = _fixture.CreateTimeoutScope();
        var geoJson = await ReadOgcAsync(VectorPayloadFormat.GeoJson, crs: null, timeout.Token).ConfigureAwait(false);
        var gml = await ReadOgcAsync(VectorPayloadFormat.Gml, crs: null, timeout.Token).ConfigureAwait(false);

        Assert.NotEmpty(geoJson.Features);
        Assert.Equal(geoJson.Features.Select(PresentAttributes), gml.Features.Select(PresentAttributes));
    }

    private Task<VectorPayloadFeatureSet> ReadOgcAsync(
        VectorPayloadFormat format, string? crs, CancellationToken cancellationToken)
        => _fixture.OgcFeaturesClient.GetItemsVectorAsync(
            _fixture.Options.OgcCollectionId, new OgcItemsParams { Limit = 100, Crs = crs }, format, cancellationToken);

    // GeoJSON writes 4, OGC GML feature_4 and WFS service.layer.4 for the same feature.
    private static string ObjectId(VectorPayloadFeature feature) => feature.Id!.Split('_', '.')[^1];

    // GML omits null attributes and writes arrays as JSON text with spaces.
    private static string PresentAttributes(VectorPayloadFeature feature)
        => string.Join("; ", feature.Attributes
            .Where(attribute => attribute.Value.ValueKind is not JsonValueKind.Null)
            .OrderBy(attribute => attribute.Key, StringComparer.Ordinal)
            .Select(attribute => $"{attribute.Key}={attribute.Value.ToString().Replace(", ", ",", StringComparison.Ordinal)}"));
}
