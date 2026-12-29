using System.Text.Json;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using NetTopologySuite.Geometries;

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

    // The server writes the line as gml:LineString on OGC API Features and as gml:Curve on WFS. On WFS it also writes
    // lines and rings from the other end, so both sides are compared in their normal form.
    [ProtocolIntegrationFact]
    public async Task GmlGeometries_OfEveryType_EqualTheGeoJsonGeometries()
    {
        const string mixedCollectionId = "1";
        using var timeout = _fixture.CreateTimeoutScope();
        var mixedTypeName = await FindFeatureTypeAsync(mixedCollectionId, timeout.Token).ConfigureAwait(false);
        var query = new OgcItemsParams { Limit = 100 };
        var geoJson = await _fixture.OgcFeaturesClient.GetItemsVectorAsync(
            mixedCollectionId, query, VectorPayloadFormat.GeoJson, timeout.Token).ConfigureAwait(false);
        var ogc = await _fixture.OgcFeaturesClient.GetItemsVectorAsync(
            mixedCollectionId, query, VectorPayloadFormat.Gml, timeout.Token).ConfigureAwait(false);
        var wfs = await _fixture.WfsClient.GetFeaturesVectorAsync(
            new GetFeaturesRequest { TypeNames = mixedTypeName, SrsName = LatitudeFirstCrs }, VectorPayloadFormat.Gml, timeout.Token).ConfigureAwait(false);

        Assert.Contains(geoJson.Features, feature => feature.Geometry is LineString);
        foreach (var gml in new[] { ogc, wfs })
        {
            Assert.Equal(geoJson.Features.Count, gml.Features.Count);
            foreach (var expected in geoJson.Features)
            {
                var actual = Assert.Single(gml.Features, feature => ObjectId(feature) == ObjectId(expected)).Geometry;
                Assert.True(
                    expected.Geometry is null ? actual is null : expected.Geometry.Normalized().EqualsExact(actual?.Normalized(), DegreeTolerance),
                    $"{expected.Geometry} was read as {actual}.");
            }
        }
    }

    // Servers differ in how they name a WFS type, but give a layer the same title on both protocols.
    private async Task<string> FindFeatureTypeAsync(string collectionId, CancellationToken cancellationToken)
    {
        var collection = await _fixture.OgcFeaturesClient.GetCollectionAsync(collectionId, cancellationToken).ConfigureAwait(false);
        var capabilities = await _fixture.WfsClient.GetCapabilitiesAsync(cancellationToken).ConfigureAwait(false);
        return Assert.Single(capabilities.FeatureTypes, type => type.Title == collection.Title).Name;
    }

    [ProtocolIntegrationFact]
    public async Task GeoParquetExport_HoldsTheAttributesOfTheGeoJson()
    {
        using var timeout = _fixture.CreateTimeoutScope();
        var geoJson = await ReadOgcAsync(VectorPayloadFormat.GeoJson, crs: null, timeout.Token).ConfigureAwait(false);

        var parquet = await ReadFeatureServerAsync(VectorPayloadFormat.GeoParquet, 4326, timeout.Token).ConfigureAwait(false);

        Assert.NotEmpty(geoJson.Features);
        Assert.Equal(geoJson.Features.Count, parquet.Features.Count);
        foreach (var (expected, actual) in geoJson.Features.Zip(parquet.Features))
        {
            Assert.All(expected.Attributes, attribute => AssertSameValue(attribute.Value, actual.Attributes[attribute.Key]));
        }
    }

    [ProtocolIntegrationFact]
    public async Task GeoParquetExport_LabelsItsGeometriesWithTheRequestedCrs()
    {
        using var timeout = _fixture.CreateTimeoutScope();
        foreach (var srid in new[] { 4326, 3857 })
        {
            var json = await ReadFeatureServerAsync(VectorPayloadFormat.GeoServicesJson, srid, timeout.Token).ConfigureAwait(false);

            var parquet = await ReadFeatureServerAsync(VectorPayloadFormat.GeoParquet, srid, timeout.Token).ConfigureAwait(false);

            Assert.NotEmpty(json.Features);
            Assert.Equal(json.Features.Count, parquet.Features.Count);
            foreach (var (expected, actual) in json.Features.Zip(parquet.Features).Where(pair => pair.First.Geometry is not null))
            {
                Assert.Equal(srid, actual.Geometry!.SRID);
                Assert.True(expected.Geometry!.EqualsExact(actual.Geometry, 1e-6), $"{expected.Geometry} was read as {actual.Geometry}.");
            }
        }
    }

    private static void AssertSameValue(JsonElement expected, JsonElement actual)
    {
        if (expected.ValueKind is JsonValueKind.Number)
        {
            Assert.Equal(expected.GetDecimal(), actual.GetDecimal());
            return;
        }

        Assert.Equal(TextOf(expected), TextOf(actual));
    }

    private Task<VectorPayloadFeatureSet> ReadFeatureServerAsync(
        VectorPayloadFormat format, int srid, CancellationToken cancellationToken)
        => _fixture.FeatureServerClient.QueryVectorAsync(
            _fixture.Options.ServiceName,
            _fixture.Options.LayerId,
            new FeatureServerQueryParams { Where = "1=1", OutFields = "*", OutSR = srid },
            format,
            cancellationToken);

    private Task<VectorPayloadFeatureSet> ReadOgcAsync(
        VectorPayloadFormat format, string? crs, CancellationToken cancellationToken)
        => _fixture.OgcFeaturesClient.GetItemsVectorAsync(
            _fixture.Options.OgcCollectionId, new OgcItemsParams { Limit = 100, Crs = crs }, format, cancellationToken);

    // GeoJSON writes 4, OGC GML feature_4 and WFS service.layer.4 for the same feature.
    private static string ObjectId(VectorPayloadFeature feature) => feature.Id!.Split('_', '.')[^1];

    // GML omits null attributes.
    private static string PresentAttributes(VectorPayloadFeature feature)
        => string.Join("; ", feature.Attributes
            .Where(attribute => attribute.Value.ValueKind is not JsonValueKind.Null)
            .OrderBy(attribute => attribute.Key, StringComparer.Ordinal)
            .Select(attribute => $"{attribute.Key}={TextOf(attribute.Value)}"));

    // GML and GeoParquet write arrays as JSON text with spaces.
    private static string TextOf(JsonElement value) => value.ToString().Replace(", ", ",", StringComparison.Ordinal);
}
