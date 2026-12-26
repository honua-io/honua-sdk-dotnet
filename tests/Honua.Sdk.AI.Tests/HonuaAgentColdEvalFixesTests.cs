// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.AI.Tools;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Moq;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaAgentColdEvalFixesTests
{
    private static readonly Uri Origin = new("https://gis.example.com");

    [Fact]
    public async Task CatalogSearch_ExposesServiceNameAndLayerIdForDiscoveryChaining()
    {
        var catalog = new Mock<IHonuaCatalogClient>();
        catalog.Setup(c => c.SearchAsync(It.IsAny<CatalogQueryOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CatalogSearchResult
            {
                TotalCount = 2,
                Items =
                [
                    new CatalogItem
                    {
                        Id = "layer-37",
                        Kind = CatalogItemKind.Layer,
                        Name = "Parcels",
                        ServiceName = "parcels",
                        LayerId = 0,
                        Description = "Parcel polygons",
                    },
                    new CatalogItem
                    {
                        Id = "doc-1",
                        Kind = CatalogItemKind.Service,
                        Name = "Orphan entry",
                    },
                ],
            });

        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = Origin, CatalogClient = catalog.Object });
        var result = await toolkit.InvokeAsync("honua_portal_search", Args("""{"query":"parcels"}"""));

        Assert.True(result.Ok, result.Error?.Message);
        var items = result.Data!.Value.GetProperty("results");
        Assert.Equal("parcels", items[0].GetProperty("serviceName").GetString());
        Assert.Equal(0, items[0].GetProperty("layerId").GetInt32());
        Assert.False(items[1].TryGetProperty("serviceName", out _));
        Assert.False(items[1].TryGetProperty("layerId", out _));
    }

    [Fact]
    public async Task QueryFeatures_NativeClient_ExposesTotalCountAndNextOffsetAcrossPages()
    {
        var queryClient = new Mock<IHonuaFeatureQueryClient>();
        queryClient.SetupSequence(c => c.QueryAsync(It.IsAny<FeatureQueryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureQueryResult
            {
                NumberMatched = 4,
                HasMoreResults = true,
                Features = [Feature(1), Feature(2)],
            })
            .ReturnsAsync(new FeatureQueryResult
            {
                NumberMatched = 4,
                HasMoreResults = false,
                Features = [Feature(3), Feature(4)],
            });

        var toolkit = new HonuaAgentToolkit(
            new HonuaAgentClients { TargetOrigin = Origin, FeatureQueryClient = queryClient.Object },
            new HonuaAgentToolkitOptions { Policy = new HonuaAgentSafetyPolicy { MaxFeatures = 50 } });

        var page1 = await toolkit.InvokeAsync("honua_query_features", Args("""{"service_id":"parcels","layer_id":0,"limit":2}"""));
        Assert.True(page1.Ok, page1.Error?.Message);
        Assert.Equal(4, page1.Data!.Value.GetProperty("totalCount").GetInt64());
        Assert.Equal(2, page1.Data.Value.GetProperty("nextOffset").GetInt64());
        Assert.True(page1.Data.Value.GetProperty("exceededTransferLimit").GetBoolean());

        var nextOffset = page1.Data.Value.GetProperty("nextOffset").GetInt64();
        var page2 = await toolkit.InvokeAsync("honua_query_features", Args($$"""{"service_id":"parcels","layer_id":0,"limit":2,"offset":{{nextOffset}}}"""));
        Assert.True(page2.Ok, page2.Error?.Message);
        Assert.Equal(4, page2.Data!.Value.GetProperty("totalCount").GetInt64());
        Assert.False(page2.Data.Value.GetProperty("exceededTransferLimit").GetBoolean());
        Assert.False(page2.Data.Value.TryGetProperty("nextOffset", out _));
    }

    [Fact]
    public async Task QueryFeatures_FeatureServerFallback_ComputesNextOffsetAndOmitsWhenComplete()
    {
        var fs = new Mock<IHonuaFeatureServerClient>();
        fs.Setup(c => c.QueryAsync("parcels", 0, It.IsAny<FeatureServerQueryParams>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, int _, FeatureServerQueryParams p, CancellationToken _) => new FeatureServerQueryResponse
            {
                ExceededTransferLimit = (p.ResultOffset ?? 0) == 2147483645,
                Features = [new FeatureServerFeature { Attributes = new Dictionary<string, JsonElement> { ["objectid"] = JsonSerializer.SerializeToElement(1) } }],
            });

        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = Origin, FeatureServerClient = fs.Object });

        var more = await toolkit.InvokeAsync("honua_query_features", Args("""{"service_id":"parcels","layer_id":0,"limit":1,"offset":2147483645}"""));
        Assert.True(more.Ok, more.Error?.Message);
        Assert.Equal(2147483646L, more.Data!.Value.GetProperty("nextOffset").GetInt64());
        Assert.False(more.Data.Value.TryGetProperty("totalCount", out _));

        var done = await toolkit.InvokeAsync("honua_query_features", Args("""{"service_id":"parcels","layer_id":0,"limit":1,"offset":5}"""));
        Assert.True(done.Ok, done.Error?.Message);
        Assert.False(done.Data!.Value.TryGetProperty("nextOffset", out _));
    }

    [Fact]
    public void ToolSchemas_DocumentDefaultsCatalogDiscoveryAndDiagnosticsLimits()
    {
        var registry = HonuaAgentToolRegistry.CreateDefault();

        var queryLimitDesc = registry.Get("honua_query_features").InputSchema
            .GetProperty("properties").GetProperty("limit").GetProperty("description").GetString()!;
        Assert.Contains("defaults to policy MaxFeatures", queryLimitDesc, StringComparison.Ordinal);

        var portalDesc = registry.Get("honua_portal_search").Description;
        Assert.Contains("native catalog", portalDesc, StringComparison.Ordinal);

        var diagLimitDesc = registry.Get("honua_admin_diagnostics").InputSchema
            .GetProperty("properties").GetProperty("limit").GetProperty("description").GetString()!;
        Assert.Contains("Findings are capped separately by policy MaxFeatures", diagLimitDesc, StringComparison.Ordinal);
        Assert.Contains("metadata.appliedLimits", diagLimitDesc, StringComparison.Ordinal);
    }

    private static FeatureRecord Feature(int id) => new()
    {
        Id = $"{id}",
        Attributes = new Dictionary<string, JsonElement> { ["objectid"] = JsonSerializer.SerializeToElement(id) },
    };

    private static Dictionary<string, JsonElement> Args(string json)
        => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;
}
