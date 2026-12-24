using System.Text.Json;
using Honua.Sdk.Processes;
using Honua.Sdk.SharedScenarios.Tests.Suite;

namespace Honua.Sdk.SharedScenarios.Tests.Live;

/// <summary>Runs the typed geoprocessing helpers against the server's own processes.</summary>
[Collection(LiveServerCollection.Name)]
[Trait("Category", "Live")]
public sealed class LiveProcessTests(LiveServer server)
{
    private const int Points900 = 72008;
    private const int ProjectedZones = 72004;
    private static readonly HonuaCrsReference WebMercator = HonuaCrsReference.FromEpsg(3857);

    [LiveFact]
    public async Task ProjectedMask_ClipsTheFeaturesItCovers()
    {
        using var timeout = LiveServer.CreateTimeout();
        using var http = CreateHttpClient();
        var client = new HonuaProcessesClient(http);
        var degrees = HonuaLayerReference.FromGeoJson(Points([-157.86, 21.31], [-150, 10]));
        var metres = HonuaLayerReference.FromGeoJson(
            Square(-17575000, 2425000, -17570000, 2432000), WebMercator);

        var clipped = await client.ClipAsync(degrees, metres, timeout.Token);
        var chained = await client.Chain(degrees).Clip(metres).Step("statistics.summarize").RunAsync(timeout.Token);

        Assert.Equal(1, FeatureCount(clipped.Outputs));
        Assert.Equal(1, FeatureCount(chained.Steps[0].Results.Outputs));
    }

    [LiveFact]
    public async Task NearestDistance_IsMeasuredInTheDeclaredCoordinateSystem()
    {
        using var timeout = LiveServer.CreateTimeout();
        using var http = CreateHttpClient();
        var client = new HonuaProcessesClient(http);
        var utm = HonuaCrsReference.FromEpsg(26910);
        var from = HonuaLayerReference.FromGeoJson(Points([500000, 4100000]), utm);
        var to = HonuaLayerReference.FromGeoJson(Points([500000, 4100100]), utm);

        var near = await client.NearAsync(from, to, timeout.Token);

        var distance = Layer(near.Outputs).GetProperty("features")[0].GetProperty("properties").GetProperty("NEAR_DIST").GetDouble();
        Assert.Equal(100, distance, 0.01);
    }

    [LiveTheory]
    [InlineData("EPSG:26910")]
    [InlineData("ESRI:102003")]
    public async Task Buffer_ReadsTheDeclaredCoordinateSystem(string crs)
    {
        using var timeout = LiveServer.CreateTimeout();
        using var http = CreateHttpClient();
        var layer = HonuaLayerReference.FromGeoJson(Points([500000, 1000000]), HonuaCrsReference.FromCode(crs));

        var buffered = await new HonuaProcessesClient(http).BufferAsync(layer, 100, timeout.Token);

        var ring = Layer(buffered.Outputs).GetProperty("features")[0].GetProperty("geometry").GetProperty("coordinates")[0];
        Assert.Equal(500100, ring.EnumerateArray().Max(static point => point[0].GetDouble()), 1.0);
    }

    [LiveTheory]
    [InlineData(Points900)]
    [InlineData(ProjectedZones)]
    public async Task BoundingBoxAndEmptySelection_OfACatalogLayer_SelectTheSameRowsAsAQuery(int layerId)
    {
        using var timeout = LiveServer.CreateTimeout();
        using var http = CreateHttpClient();
        var client = new HonuaProcessesClient(http);
        var expected = await CountInBoxAsync(http, layerId, timeout.Token);
        var box = HonuaLayerReference.FromCatalogLayer(layerId, new HonuaLayerSelection { Bbox = [-158.1, 21.2, -157.8, 21.4] });
        var nothing = HonuaLayerReference.FromCatalogLayer(layerId, new HonuaLayerSelection { ObjectIds = [] });

        var inBox = await client.BufferAsync(box, 1, timeout.Token);
        var none = await client.BufferAsync(nothing, 1, timeout.Token);

        Assert.True(expected > 0);
        Assert.Equal(expected, FeatureCount(inBox.Outputs));
        Assert.Equal(0, FeatureCount(none.Outputs));
    }

    [LiveFact]
    public async Task RawResponseMode_ReturnsTheLayerItself()
    {
        using var timeout = LiveServer.CreateTimeout();
        using var http = CreateHttpClient();
        var options = new HonuaBufferOptions { Distance = 100, Execution = new HonuaGeoprocessingExecutionOptions { ResponseMode = "raw" } };

        var raw = await new HonuaProcessesClient(http).BufferAsync(
            HonuaLayerReference.FromGeoJson(Points([-157.86, 21.31])), options, timeout.Token);

        Assert.Equal("FeatureCollection", raw.Outputs["type"].GetString());
    }

    [LiveFact]
    public async Task PersistingALayerOutsideAWorkflow_IsRefusedWithoutAJob()
    {
        using var timeout = LiveServer.CreateTimeout();
        using var http = CreateHttpClient();
        var layer = HonuaLayerReference.FromGeoJson(Points([-157.86, 21.31]));

        await Assert.ThrowsAsync<NotSupportedException>(() => new HonuaProcessesClient(http).PersistLayerAsync(
            layer, HonuaLayerDestination.Create("parcels", 4326), timeout.Token));
    }

    private HttpClient CreateHttpClient()
    {
        var http = new HttpClient { BaseAddress = server.Environment.Server };
        http.DefaultRequestHeaders.Add("X-API-Key", server.Environment.ApiKey);
        return http;
    }

    private static async Task<int> CountInBoxAsync(HttpClient http, int layerId, CancellationToken cancellationToken)
    {
        var body = await http.GetStringAsync(new Uri(
            $"/rest/services/sdk_conformance/FeatureServer/{layerId}/query?where=1%3D1&returnCountOnly=true&f=json" +
            "&geometry=-158.1,21.2,-157.8,21.4&geometryType=esriGeometryEnvelope&inSR=4326", UriKind.Relative), cancellationToken);
        return JsonElement.Parse(body).GetProperty("count").GetInt32();
    }

    private static int FeatureCount(Dictionary<string, JsonElement> outputs) => Layer(outputs).GetProperty("features").GetArrayLength();

    private static JsonElement Layer(Dictionary<string, JsonElement> outputs) => Assert.Single(outputs).Value.GetProperty("value");

    private static string Points(params double[][] coordinates) => Collection(coordinates.Select(
        point => $$"""{"type":"Point","coordinates":{{JsonSerializer.Serialize(point)}}}"""));

    private static string Square(double west, double south, double east, double north)
    {
        double[][] ring = [[west, south], [east, south], [east, north], [west, north], [west, south]];
        return Collection([$$"""{"type":"Polygon","coordinates":[{{JsonSerializer.Serialize(ring)}}]}"""]);
    }

    private static string Collection(IEnumerable<string> geometries) =>
        """{"type":"FeatureCollection","features":[""" +
        string.Join(",", geometries.Select(geometry => $$"""{"type":"Feature","properties":{},"geometry":{{geometry}} }""")) + "]}";
}
