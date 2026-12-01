// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.AI.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Moq;

using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaAgentNativeClientTests
{
    private static readonly Uri TargetUri = new("https://gis.example.com");

    [Fact]
    public async Task QueryAndDescribe_UseSourceFactoryWithoutFeatureServerClient()
    {
        var source = new Mock<IHonuaSource>();
        source.Setup(s => s.QueryAsync(It.IsAny<SourceQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureQueryResult
            {
                ObjectIdFieldName = "OBJECTID",
                Features =
                [
                    new FeatureRecord
                    {
                        Id = "1",
                        Attributes = new Dictionary<string, JsonElement> { ["name"] = JsonSerializer.SerializeToElement("Lot A") },
                    },
                ],
            });
        source.Setup(s => s.GetDescriptorAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SourceDescriptor
            {
                Id = "parcels/0",
                Protocol = FeatureProtocolIds.Grpc,
                Locator = new SourceLocator { ServiceId = "parcels", LayerId = 0 },
                Capabilities = [FeatureCapabilities.Query],
                Schema = new SourceSchema
                {
                    ObjectIdField = "OBJECTID",
                    GeometryType = FeatureSpatialGeometryType.Polygon,
                    Fields = [new SourceField { Name = "OBJECTID", Type = "Int64", Nullable = false }],
                },
            });

        var factory = new Mock<IHonuaSourceFactory>();
        factory.Setup(f => f.Layer("parcels", 0, null)).Returns(source.Object);

        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = TargetUri, SourceFactory = factory.Object });
        var queryResult = await toolkit.InvokeAsync("honua_query_features", Parse("""{"service_id":"parcels","layer_id":0}"""));
        var descResult = await toolkit.InvokeAsync("honua_describe_layer", Parse("""{"service_id":"parcels","layer_id":0}"""));

        Assert.True(queryResult.Ok);
        Assert.Equal(1, queryResult.Data!.Value.GetProperty("count").GetInt32());
        Assert.True(descResult.Ok);
        Assert.Equal("OBJECTID", descResult.Data!.Value.GetProperty("objectIdField").GetString());
    }

    [Fact]
    public async Task PortalSearch_FallsBackToCatalogClientWhenPortalClientIsAbsent()
    {
        var catalog = new Mock<IHonuaCatalogClient>();
        catalog.Setup(c => c.SearchAsync(It.IsAny<CatalogQueryOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CatalogSearchResult
            {
                TotalCount = 1,
                Items = [new CatalogItem { Id = "svc-1", Kind = CatalogItemKind.Service, Name = "Parcels", Owner = "gis" }],
            });

        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = TargetUri, CatalogClient = catalog.Object });
        var result = await toolkit.InvokeAsync("honua_portal_search", Parse("""{"query":"Parcels"}"""));

        Assert.True(result.Ok);
        Assert.Equal(1, result.Data!.Value.GetProperty("total").GetInt32());
    }

    [Fact]
    public void AddHonuaAI_InfersOriginFromRegisteredClientOriginsAndRootOverload()
    {
        var services = new ServiceCollection();
        services.AddHonuaAdmin(o => o.BaseAddress = new Uri("https://admin.example.com"));
        services.AddHonuaAI();

        using var provider = services.BuildServiceProvider();
        Assert.Equal(new Uri("https://admin.example.com"), provider.GetRequiredService<HonuaAgentToolkit>().TargetOrigin);

        var explicitServices = new ServiceCollection();
        explicitServices.AddHonuaAI(TargetUri);
        using var explicitProvider = explicitServices.BuildServiceProvider();
        Assert.Equal(TargetUri, explicitProvider.GetRequiredService<HonuaAgentToolkit>().TargetOrigin);
    }

    private static IReadOnlyDictionary<string, JsonElement> Parse(string json)
        => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;
}
