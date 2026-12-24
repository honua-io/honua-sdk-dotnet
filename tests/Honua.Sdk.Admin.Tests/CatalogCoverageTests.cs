using System.Net;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Admin.Tests.Fixtures;

namespace Honua.Sdk.Admin.Tests;

public sealed class CatalogCoverageTests
{
    private const string ConnectionId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";

    [Theory]
    [InlineData("Polygon", "parks")]
    [InlineData("esriGeometryPoint", "parks")]
    [InlineData("LineString", "maps")]
    [InlineData("MultiPatch", "")]
    public async Task ServicesAreFilteredByTheGeometryOfTheirLayers(string geometryType, string expected)
    {
        var services = await Client().ListServicesAsync(new CatalogQueryOptions { GeometryTypes = [geometryType] });

        Assert.Equal(expected, string.Join(',', services.Select(service => service.Name)));
    }

    [Fact]
    public async Task LayerList_HoldsTablesAndLayersOfServicesWithoutAFeatureServer()
    {
        var client = Client();

        var layers = await client.ListLayersAsync();
        var page = await client.SearchAsync(new CatalogQueryOptions { Kinds = [CatalogItemKind.Layer], SortBy = CatalogSortBy.ServiceName, Limit = 10 });

        Assert.Equal(["maps/0", "parks/0", "parks/1", "parks/2"], layers.Select(layer => layer.Id).Order());
        Assert.Equal(layers.Count, page.TotalCount);
        Assert.Null(layers.Single(layer => layer.Id == "parks/2").GeometryType);
        Assert.Equal(("Polyline", null), (layers.Single(layer => layer.Id == "maps/0").GeometryType, layers.Single(layer => layer.Id == "maps/0").SourceDescriptor));
        Assert.Equal("Roads", (await client.GetLayerAsync("maps", 0))?.Name);
    }

    [Fact]
    public async Task LayersOfOneServiceOnTwoConnections_AreAllListed()
    {
        const string other = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
        var client = Client(uri => uri.AbsolutePath switch
        {
            "/api/v1/admin/services/" => TestHelpers.CreateJsonResponse(Page(
                new { serviceName = "maps", layerCount = 2, enabledProtocols = new[] { "MapServer" }, connectionId = ConnectionId })),
            "/api/v1/admin/connections/" => TestHelpers.CreateJsonResponse(new[] { new { connectionId = ConnectionId }, new { connectionId = other } }),
            $"/api/v1/admin/connections/{other}/layers/" => TestHelpers.CreateJsonResponse(Page(
                new { layerId = 7, serviceLayerIndex = 1, layerName = "Rivers", geometryType = "LineString", enabled = true, serviceName = "maps" })),
            _ => Reply(uri),
        });

        Assert.Equal(["maps/0", "maps/1"], (await client.ListLayersAsync()).Select(layer => layer.Id).Order());
        Assert.Equal("Rivers", (await client.GetLayerAsync("maps", 1))?.Name);
    }

    private static HonuaCatalogClient Client() => Client(Reply);

    private static HonuaCatalogClient Client(Func<Uri, HttpResponseMessage> reply) => new(new HttpClient(new MockHttpHandler(request => Task.FromResult(reply(request.RequestUri!))))
    {
        BaseAddress = new Uri("http://localhost:5000"),
    });

    private static HttpResponseMessage Reply(Uri uri) => uri.AbsolutePath switch
    {
        "/api/v1/admin/services/" => TestHelpers.CreateJsonResponse(Page(
            new { serviceName = "maps", layerCount = 1, enabledProtocols = new[] { "MapServer" }, connectionId = ConnectionId },
            new { serviceName = "parks", layerCount = 3, enabledProtocols = new[] { "FeatureServer" }, connectionId = ConnectionId })),
        $"/api/v1/admin/connections/{ConnectionId}/layers/" => TestHelpers.CreateJsonResponse(Page(
            new { layerId = 41, serviceLayerIndex = 0, layerName = "Roads", geometryType = "MultiLineString", enabled = true, serviceName = "maps" })),
        "/rest/services/parks/FeatureServer" => TestHelpers.CreateRawJsonResponse(new
        {
            layers = new[] { new { id = 0, name = "Trees", geometryType = "esriGeometryPoint" }, new { id = 1, name = "Lawns", geometryType = "esriGeometryPolygon" } },
            tables = new[] { new { id = 2, name = "Visits" } },
        }),
        "/rest/services/parks/FeatureServer/0" => TestHelpers.CreateRawJsonResponse(new { id = 0, name = "Trees", geometryType = "esriGeometryPoint" }),
        "/rest/services/parks/FeatureServer/1" => TestHelpers.CreateRawJsonResponse(new { id = 1, name = "Lawns", geometryType = "esriGeometryPolygon" }),
        "/rest/services/parks/FeatureServer/2" => TestHelpers.CreateRawJsonResponse(new { id = 2, name = "Visits", type = "Table" }),
        var path => TestHelpers.CreateErrorResponse(HttpStatusCode.NotFound, path),
    };

    private static object Page(params object[] items) => new { items, page = 1, pageSize = 100, total = items.Length, layerTotal = 0 };
}
