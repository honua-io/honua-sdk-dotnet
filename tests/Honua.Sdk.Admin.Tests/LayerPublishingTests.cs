// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Admin.Tests.Fixtures;

namespace Honua.Sdk.Admin.Tests;

public sealed class LayerPublishingTests
{
    private const string ConnectionId = "11111111-1111-1111-1111-111111111111";

    private static object CreateLayerSummary(int layerId = 0, string serviceName = "default") => new
    {
        layerId,
        layerName = "test_layer",
        schema = "public",
        table = "test_table",
        geometryType = "Point",
        srid = 4326,
        primaryKey = "gid",
        fieldCount = 5,
        enabled = true,
        serviceName
    };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PublishLayerAsync_OptionalEditConfigurationPreservesDefaults(bool editable)
    {
        var client = TestHelpers.CreateClient(async req =>
        {
            using var body = JsonDocument.Parse(await req.Content!.ReadAsStringAsync());
            var root = body.RootElement;
            if (editable)
            {
                Assert.Equal("managed", root.GetProperty("storageMode").GetString());
                Assert.Equal(new[] { "Query", "Create", "Update", "Delete" }, root.GetProperty("capabilities").EnumerateArray().Select(value => value.GetString()));
            }
            else
            {
                Assert.False(root.TryGetProperty("storageMode", out _));
                Assert.False(root.TryGetProperty("capabilities", out _));
            }

            return TestHelpers.CreateJsonResponse(CreateLayerSummary(42), HttpStatusCode.Created);
        });
        await client.PublishLayerAsync(ConnectionId, new PublishLayerRequest
        {
            Schema = "public",
            Table = "test_table",
            LayerName = "test_layer",
            StorageMode = editable ? "managed" : null,
            Capabilities = editable ? ["Query", "Create", "Update", "Delete"] : null
        });
    }

    [Fact]
    public async Task ListLayersAsync_WithoutServiceName_ListsLayersAcrossAllServices()
    {
        var queriedServices = new List<string>();
        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            if (req.RequestUri!.AbsolutePath == "/api/v1/admin/services/")
            {
                return Task.FromResult(TestHelpers.CreateJsonResponse(new
                {
                    items = new[]
                    {
                        new { serviceName = "default", layerCount = 1 },
                        new { serviceName = "roads", layerCount = 2 },
                        new { serviceName = "roads", layerCount = 2 },
                    },
                    page = 1,
                    pageSize = 100,
                    total = 3,
                    layerTotal = 3
                }));
            }

            Assert.Equal($"/api/v1/admin/connections/{ConnectionId}/layers/", req.RequestUri.AbsolutePath);
            var query = req.RequestUri.Query;
            Assert.Contains("page=1", query, StringComparison.Ordinal);
            Assert.Contains("pageSize=100", query, StringComparison.Ordinal);
            if (query.Contains("serviceName=default", StringComparison.Ordinal))
            {
                queriedServices.Add("default");
                return Task.FromResult(LayerPageResponse(CreateLayerSummary(0, "default")));
            }

            Assert.Contains("serviceName=roads", query, StringComparison.Ordinal);
            queriedServices.Add("roads");
            return Task.FromResult(LayerPageResponse(CreateLayerSummary(1, "roads"), CreateLayerSummary(2, "roads")));
        });

        var result = await client.ListLayersAsync(ConnectionId);

        Assert.Equal(["default", "roads"], queriedServices);
        Assert.Equal([0, 1, 2], result.Select(layer => layer.LayerId));
        Assert.Equal(["default", "roads", "roads"], result.Select(layer => layer.ServiceName));
    }

    [Fact]
    public async Task ListLayersAsync_WithoutServiceName_ReturnsEmptyWhenNoServicesExist()
    {
        var requests = new List<string>();
        var client = TestHelpers.CreateClient(req =>
        {
            requests.Add(req.RequestUri!.AbsolutePath);
            return Task.FromResult(TestHelpers.CreateJsonResponse(TestHelpers.EmptyServicePage()));
        });

        var result = await client.ListLayersAsync(ConnectionId);

        Assert.Empty(result);
        Assert.Equal(["/api/v1/admin/services/"], requests);
    }

    [Fact]
    public async Task ListLayersAsync_WithServiceName_PassesQueryParamWithoutListingServices()
    {
        var requests = new List<string>();
        var client = TestHelpers.CreateClient(req =>
        {
            requests.Add(req.RequestUri!.AbsolutePath);
            Assert.Contains("serviceName=myservice", req.RequestUri.Query, StringComparison.Ordinal);
            Assert.Contains("page=1", req.RequestUri.Query, StringComparison.Ordinal);
            Assert.Contains("pageSize=100", req.RequestUri.Query, StringComparison.Ordinal);
            return Task.FromResult(TestHelpers.CreateJsonResponse(TestHelpers.EmptyLayerPage()));
        });

        await client.ListLayersAsync(ConnectionId, serviceName: "myservice");

        Assert.Equal([$"/api/v1/admin/connections/{ConnectionId}/layers/"], requests);
    }

    [Fact]
    public async Task ListLayersAsync_InvalidConnectionId_ThrowsBeforeSendingRequest()
    {
        var client = TestHelpers.CreateClient(_ => throw new InvalidOperationException("HTTP should not be called."));

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => client.ListLayersAsync("not-a-guid"));

        Assert.Equal("connectionId", ex.ParamName);
    }

    private static HttpResponseMessage LayerPageResponse(params object[] layers)
        => TestHelpers.CreateJsonResponse(new
        {
            items = layers,
            page = 1,
            pageSize = 100,
            total = layers.Length
        });

    [Fact]
    public async Task PublishLayerAsync_SendsPostAndReturnsSummary()
    {
        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.Contains($"/admin/connections/{ConnectionId}/layers/", req.RequestUri!.PathAndQuery);
            return Task.FromResult(TestHelpers.CreateJsonResponse(CreateLayerSummary(42), HttpStatusCode.Created));
        });

        var result = await client.PublishLayerAsync(ConnectionId, new PublishLayerRequest
        {
            Schema = "public",
            Table = "test_table",
            LayerName = "test_layer"
        });

        Assert.Equal(42, result.LayerId);
        Assert.Equal("test_layer", result.LayerName);
    }

    [Fact]
    public async Task SetLayerEnabledAsync_SendsPutAndReturnsSummary()
    {
        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Equal(HttpMethod.Put, req.Method);
            Assert.Contains($"/admin/connections/{ConnectionId}/layers/5/enabled", req.RequestUri!.PathAndQuery);
            return Task.FromResult(TestHelpers.CreateJsonResponse(CreateLayerSummary(5)));
        });

        var result = await client.SetLayerEnabledAsync(ConnectionId, 5, true);

        Assert.Equal(5, result.LayerId);
    }

    [Fact]
    public async Task SetServiceLayersEnabledAsync_ReturnsAllLayers()
    {
        var layers = new[] { CreateLayerSummary(0), CreateLayerSummary(1) };

        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Equal(HttpMethod.Put, req.Method);
            Assert.Contains($"/admin/connections/{ConnectionId}/layers/enabled", req.RequestUri!.PathAndQuery);
            return Task.FromResult(TestHelpers.CreateJsonResponse(layers));
        });

        var result = await client.SetServiceLayersEnabledAsync(ConnectionId, false);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public async Task DiscoverTablesAsync_ReturnsDiscoveredTables()
    {
        var discoveryResponse = new
        {
            tables = new[]
            {
                new
                {
                    schema = "public",
                    table = "cities",
                    geometryColumn = "geom",
                    geometryType = "POINT",
                    srid = 4326,
                    estimatedRows = (long?)5000,
                    columns = new[]
                    {
                        new { name = "gid", dataType = "integer", isNullable = false, isPrimaryKey = true, maxLength = (int?)null },
                        new { name = "name", dataType = "varchar", isNullable = true, isPrimaryKey = false, maxLength = (int?)255 }
                    }
                }
            }
        };

        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Contains($"/admin/connections/{ConnectionId}/tables", req.RequestUri!.PathAndQuery);
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(discoveryResponse));
        });

        var result = await client.DiscoverTablesAsync(ConnectionId);

        Assert.Single(result.Tables);
        Assert.Equal("cities", result.Tables[0].Table);
        Assert.Equal(2, result.Tables[0].Columns.Count);
    }

    [Fact]
    public async Task GetLayerStyleAsync_ReturnsStyle()
    {
        var style = new
        {
            mapLibreStyle = JsonElement.Parse("{\"layers\":[]}"),
            drawingInfo = (JsonElement?)null
        };

        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Contains("/admin/metadata/layers/7/style", req.RequestUri!.PathAndQuery);
            return Task.FromResult(TestHelpers.CreateJsonResponse(style));
        });

        var result = await client.GetLayerStyleAsync(7);

        Assert.NotNull(result);
    }

    [Fact]
    public async Task UpdateLayerStyleAsync_SendsPutAndReturnsStyle()
    {
        var style = new
        {
            mapLibreStyle = JsonElement.Parse("{\"layers\":[{\"id\":\"fill\"}]}"),
            drawingInfo = (JsonElement?)null
        };

        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Equal(HttpMethod.Put, req.Method);
            Assert.Contains("/admin/metadata/layers/7/style", req.RequestUri!.PathAndQuery);
            return Task.FromResult(TestHelpers.CreateJsonResponse(style));
        });

        var result = await client.UpdateLayerStyleAsync(7, new LayerStyleUpdateRequest
        {
            MapLibreStyle = JsonElement.Parse("{\"layers\":[{\"id\":\"fill\"}]}")
        });

        Assert.NotNull(result);
    }

    [Fact]
    public async Task DiscoverTablesAsync_InvalidConnectionId_ThrowsBeforeSendingRequest()
    {
        var requestSent = false;
        var client = TestHelpers.CreateClient(_ =>
        {
            requestSent = true;
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(new { tables = Array.Empty<object>() }));
        });

        var ex = await Assert.ThrowsAsync<ArgumentException>(() => client.DiscoverTablesAsync("bad-id"));

        Assert.Equal("connectionId", ex.ParamName);
        Assert.False(requestSent);
    }
}
