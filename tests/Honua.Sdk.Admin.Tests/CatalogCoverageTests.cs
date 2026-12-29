using System.Net;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Admin.Exceptions;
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
    public async Task ServiceWhoseLayerListNamesNoGeometry_IsFilteredByItsLayers()
    {
        var client = Client(uri => uri.AbsolutePath == "/rest/services/parks/FeatureServer"
            ? TestHelpers.CreateRawJsonResponse(new { layers = new[] { new { id = 0, name = "Trees" }, new { id = 1, name = "Lawns" } } })
            : Reply(uri));

        var services = await client.ListServicesAsync(new CatalogQueryOptions { GeometryTypes = ["Polygon"] });

        Assert.Equal("parks", Assert.Single(services).Name);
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

    [Theory]
    [InlineData("None", "parks/2")]
    [InlineData("", "parks/2")]
    [InlineData("Point", "parks/0")]
    public async Task LayersAreFilteredByGeometry(string geometryType, string expected)
        => Assert.Equal([expected], (await Client().ListLayersAsync(new CatalogQueryOptions { GeometryTypes = [geometryType] })).Select(layer => layer.Id));

    [Fact]
    public async Task LayersOfOneServiceOnTwoConnections_AreAllListed()
    {
        const string other = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
        const string broken = "cccccccc-cccc-cccc-cccc-cccccccccccc";
        const string retired = "dddddddd-dddd-dddd-dddd-dddddddddddd";
        var client = Client(uri => uri.AbsolutePath switch
        {
            "/api/v1/admin/services/" => TestHelpers.CreateJsonResponse(Page(
                new { serviceName = "maps", layerCount = 2, enabledProtocols = new[] { "MapServer" }, connectionId = ConnectionId })),
            "/api/v1/admin/connections/" => TestHelpers.CreateJsonResponse(new[] { Connection(ConnectionId), Connection(broken), Connection(retired, isActive: false), Connection(other) }),
            $"/api/v1/admin/connections/{other}/layers/" => TestHelpers.CreateJsonResponse(Page(
                new { layerId = 7, serviceLayerIndex = 1, layerName = "Rivers", geometryType = "LineString", enabled = true, serviceName = "maps" })),
            _ => Reply(uri),
        });

        Assert.Equal(["maps/0", "maps/1"], (await client.ListLayersAsync()).Select(layer => layer.Id).Order());
        Assert.Equal("Rivers", (await client.GetLayerAsync("maps", 1))?.Name);
    }

    [Theory]
    [InlineData("ImageServer")]
    [InlineData("ImageServer", "Wcs", "OGC-API-Coverages")]
    public async Task ImageService_AsksNoConnectionForLayers(params string[] protocols)
    {
        var client = Client(uri => uri.AbsolutePath == "/api/v1/admin/services/"
            ? TestHelpers.CreateJsonResponse(Page(new { serviceName = "photos", layerCount = 1, enabledProtocols = protocols, connectionId = ConnectionId }))
            : throw new InvalidOperationException($"{uri} was requested."));

        Assert.Empty(await client.ListLayersAsync());
    }

    [Theory]
    [InlineData("cccccccc-cccc-cccc-cccc-cccccccccccc", ConnectionId)]
    [InlineData(ConnectionId, "cccccccc-cccc-cccc-cccc-cccccccccccc")]
    public async Task MissingLayersOnAnUnreadableConnection_AreReported(string broken, string readable)
    {
        var client = Client(uri => uri.AbsolutePath switch
        {
            "/api/v1/admin/services/" => TestHelpers.CreateJsonResponse(Page(
                new { serviceName = "maps", layerCount = 2, enabledProtocols = new[] { "MapServer" }, connectionId = ConnectionId })),
            "/api/v1/admin/connections/" => TestHelpers.CreateJsonResponse(new[] { Connection(readable), Connection(broken) }),
            var path when path == $"/api/v1/admin/connections/{broken}/layers/" => TestHelpers.CreateErrorResponse(HttpStatusCode.ServiceUnavailable, "offline"),
            var path when path == $"/api/v1/admin/connections/{readable}/layers/" => Reply(new Uri(uri, $"/api/v1/admin/connections/{ConnectionId}/layers/")),
            _ => Reply(uri),
        });

        var failure = await Assert.ThrowsAsync<HonuaAdminOperationException>(() => client.ListLayersAsync());

        Assert.Equal(HttpStatusCode.ServiceUnavailable, failure.StatusCode);
        Assert.Contains("'maps'", failure.Message, StringComparison.Ordinal);
        Assert.Empty(await client.ListLayersAsync(new CatalogQueryOptions { ServiceTypes = ["FeatureServer"] }));
    }

    [Fact]
    public async Task MissingLayersWithInactiveConnectionSkipped_AreReported()
    {
        const string retired = "dddddddd-dddd-dddd-dddd-dddddddddddd";
        var client = Client(uri => uri.AbsolutePath switch
        {
            "/api/v1/admin/services/" => TestHelpers.CreateJsonResponse(Page(
                new { serviceName = "maps", layerCount = 2, enabledProtocols = new[] { "MapServer" }, connectionId = ConnectionId })),
            "/api/v1/admin/connections/" => TestHelpers.CreateJsonResponse(new[] { Connection(ConnectionId), Connection(retired, isActive: false) }),
            _ => Reply(uri),
        });

        var failure = await Assert.ThrowsAsync<HonuaAdminOperationException>(() => client.ListLayersAsync());

        Assert.Contains("'maps'", failure.Message, StringComparison.Ordinal);
        Assert.Contains(retired, failure.Message, StringComparison.Ordinal);
        Assert.Contains("inactive", failure.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ServiceWhoseNamedConnectionListsEveryLayer_DoesNotListOtherConnections()
    {
        var client = Client(uri => uri.AbsolutePath == "/api/v1/admin/connections/"
            ? throw new InvalidOperationException("Other connections should not be listed.")
            : Reply(uri));

        var layers = await client.ListLayersAsync(new CatalogQueryOptions { ServiceTypes = ["MapServer"] });

        Assert.Equal("maps/0", Assert.Single(layers).Id);
    }

    [Fact]
    public async Task ServiceWithAllLayersFoundAndAnInactiveConnection_DoesNotThrow()
    {
        const string retired = "dddddddd-dddd-dddd-dddd-dddddddddddd";
        const string other = "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb";
        var client = Client(uri => uri.AbsolutePath switch
        {
            "/api/v1/admin/services/" => TestHelpers.CreateJsonResponse(Page(
                new { serviceName = "maps", layerCount = 2, enabledProtocols = new[] { "MapServer" }, connectionId = ConnectionId })),
            "/api/v1/admin/connections/" => TestHelpers.CreateJsonResponse(new[] { Connection(ConnectionId), Connection(retired, isActive: false), Connection(other) }),
            $"/api/v1/admin/connections/{other}/layers/" => TestHelpers.CreateJsonResponse(Page(
                new { layerId = 7, serviceLayerIndex = 1, layerName = "Rivers", geometryType = "LineString", enabled = true, serviceName = "maps" })),
            _ => Reply(uri),
        });

        Assert.Equal(["maps/0", "maps/1"], (await client.ListLayersAsync(new CatalogQueryOptions { ServiceTypes = ["MapServer"] })).Select(layer => layer.Id).Order());
    }

    [Fact]
    public async Task PublishedLayerWithoutServiceLayerIndex_ThrowsInsteadOfUsingStorageLayerId()
    {
        var client = Client(uri => uri.AbsolutePath switch
        {
            "/api/v1/admin/services/" => TestHelpers.CreateJsonResponse(Page(
                new { serviceName = "maps", layerCount = 1, enabledProtocols = new[] { "MapServer" }, connectionId = ConnectionId })),
            $"/api/v1/admin/connections/{ConnectionId}/layers/" => TestHelpers.CreateJsonResponse(Page(
                new { layerId = 41, layerName = "Roads", geometryType = "MultiLineString", enabled = true, serviceName = "maps" })),
            _ => Reply(uri),
        });

        var failure = await Assert.ThrowsAsync<HonuaAdminOperationException>(() => client.ListLayersAsync());

        Assert.Contains("41", failure.Message, StringComparison.Ordinal);
        Assert.Contains("service layer index", failure.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PublishedLayerWithDifferentStorageIdAndServiceLayerIndex_UsesServiceLayerIndex()
    {
        var layers = await Client().ListLayersAsync(new CatalogQueryOptions { ServiceTypes = ["MapServer"] });

        var layer = Assert.Single(layers);
        Assert.Equal("maps/0", layer.Id);
        Assert.Equal(0, layer.LayerId);
    }

    private static object Connection(string id, bool isActive = true) => new { connectionId = id, name = id, isActive };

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
