using System.Text.Json;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.ProtocolIntegration.Tests;

[Collection(ProtocolIntegrationCollection.Name)]
[Trait("Category", "ProtocolIntegration")]
public sealed class RasterProtocolIntegrationTests(ProtocolIntegrationFixture fixture)
{
    private readonly ProtocolIntegrationFixture _fixture = fixture;

    [ProtocolIntegrationFact]
    public async Task Statistics_OfAPolygon_CountOnlyItsPixels()
    {
        using var timeout = _fixture.CreateTimeoutScope();
        var box = new FeatureBoundingBox { MinX = -122.48, MinY = 37.72, MaxX = -122.38, MaxY = 37.82, Crs = "EPSG:4326" };
        var request = new RasterCoverageStatisticsRequest { Source = new SpatialDataSource { ServiceId = _fixture.Options.ServiceName } };
        var lowerLeftHalfOfTheBox = new FeatureSpatialFilter
        {
            Geometry = JsonElement.Parse("""{"rings":[[[-122.48,37.72],[-122.48,37.82],[-122.38,37.72],[-122.48,37.72]]]}"""),
            Crs = "EPSG:4326",
        };

        var whole = await _fixture.ImageServerRasterDataClient.GetCoverageStatisticsAsync(
            request with { Extent = box }, timeout.Token).ConfigureAwait(false);
        var half = await _fixture.ImageServerRasterDataClient.GetCoverageStatisticsAsync(
            request with { AreaOfInterest = lowerLeftHalfOfTheBox }, timeout.Token).ConfigureAwait(false);

        Assert.InRange((double)PixelCount(half) / PixelCount(whole), 0.45, 0.55);
    }

    private static long PixelCount(RasterCoverageStatisticsResponse response) => Assert.Single(response.Bands).Count!.Value;
}
