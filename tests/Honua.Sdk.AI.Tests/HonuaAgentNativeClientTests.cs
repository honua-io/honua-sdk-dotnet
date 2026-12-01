// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.AI.Extensions;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.AI.Tools;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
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

    [Fact]
    public async Task AddHonuaAI_SupportsIOptionsConfigurePostConfigureAndValidateOnStart()
    {
        var services = new ServiceCollection();
        services.AddHonuaAI(o => o.Policy = new HonuaAgentSafetyPolicy { MaxFeatures = 100 });
        services.Configure<HonuaAgentToolkitOptions>(o => o.TargetOrigin = new Uri("https://configured.example.com"));
        services.PostConfigure<HonuaAgentToolkitOptions>(o => o.Policy = new HonuaAgentSafetyPolicy { MaxFeatures = 77 });

        using var provider = services.BuildServiceProvider();
        await provider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None);
        var options = provider.GetRequiredService<IOptions<HonuaAgentToolkitOptions>>().Value;
        var toolkit = provider.GetRequiredService<HonuaAgentToolkit>();

        Assert.Equal(77, options.Policy.MaxFeatures);
        Assert.Equal(77, provider.GetRequiredService<HonuaAgentSafetyPolicy>().MaxFeatures);
        Assert.Equal(new Uri("https://configured.example.com"), toolkit.TargetOrigin);

        var invalid = new ServiceCollection();
        invalid.AddHonuaAI(o => o.TargetOrigin = new Uri("/relative", UriKind.Relative));
        using var invalidProvider = invalid.BuildServiceProvider();
        await Assert.ThrowsAsync<OptionsValidationException>(
            () => invalidProvider.GetRequiredService<IAsyncStartupValidator>().ValidateAsync(CancellationToken.None));
    }

    [Fact]
    public async Task QueryFeatures_ExposesCanonicalSchemaAndAcceptsCanonicalAndLegacyAliases()
    {
        var spec = HonuaAgentToolRegistry.CreateDefault().Get("honua_query_features");
        var properties = spec.InputSchema.GetProperty("properties");
        Assert.True(properties.TryGetProperty("fields", out _));
        Assert.True(properties.TryGetProperty("include_geometry", out _));
        Assert.True(properties.TryGetProperty("output_crs", out _));
        Assert.False(properties.TryGetProperty("out_fields", out _));
        Assert.False(properties.TryGetProperty("return_geometry", out _));
        Assert.False(properties.TryGetProperty("out_sr", out _));

        var capturedQueries = new List<SourceQuery>();
        var source = new Mock<IHonuaSource>();
        source.Setup(s => s.QueryAsync(It.IsAny<SourceQuery>(), It.IsAny<CancellationToken>()))
            .Callback<SourceQuery, CancellationToken>((q, _) => capturedQueries.Add(q))
            .ReturnsAsync(new FeatureQueryResult { Features = [] });
        var factory = new Mock<IHonuaSourceFactory>();
        factory.Setup(f => f.Layer("parcels", 0, null)).Returns(source.Object);

        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = TargetUri, SourceFactory = factory.Object });
        var canonical = await toolkit.InvokeAsync(
            "honua_query_features",
            Parse("""{"service_id":"parcels","layer_id":0,"fields":["name"],"include_geometry":true,"output_crs":"EPSG:4326"}"""));
        var legacy = await toolkit.InvokeAsync(
            "honua_query_features",
            Parse("""{"service_id":"parcels","layer_id":0,"out_fields":["apn"],"return_geometry":true,"out_sr":3857}"""));

        Assert.True(canonical.Ok);
        Assert.True(legacy.Ok);
        Assert.Equal(["name"], capturedQueries[0].Fields);
        Assert.True(capturedQueries[0].IncludeGeometry);
        Assert.Equal("EPSG:4326", capturedQueries[0].OutputCrs);
        Assert.Equal(["apn"], capturedQueries[1].Fields);
        Assert.True(capturedQueries[1].IncludeGeometry);
        Assert.Equal("EPSG:3857", capturedQueries[1].OutputCrs);
    }

    [Fact]
    public async Task QueryFeatures_FeatureServerFallbackAcceptsCanonicalParameters()
    {
        FeatureServerQueryParams? capturedFs = null;
        var fs = new Mock<IHonuaFeatureServerClient>();
        fs.Setup(c => c.QueryAsync("parcels", 0, It.IsAny<FeatureServerQueryParams>(), It.IsAny<CancellationToken>()))
            .Callback<string, int, FeatureServerQueryParams, CancellationToken>((_, _, p, _) => capturedFs = p)
            .ReturnsAsync(new FeatureServerQueryResponse { Features = [] });

        var fsToolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = TargetUri, FeatureServerClient = fs.Object });
        var fsResult = await fsToolkit.InvokeAsync(
            "honua_query_features",
            Parse("""{"service_id":"parcels","layer_id":0,"fields":["id","name"],"include_geometry":true,"output_crs":"EPSG:4326"}"""));

        Assert.True(fsResult.Ok);
        Assert.Equal("id,name", capturedFs?.OutFields);
        Assert.True(capturedFs?.ReturnGeometry);
        Assert.Equal(4326, capturedFs?.OutSR);

        var urnResult = await fsToolkit.InvokeAsync(
            "honua_query_features",
            Parse("""{"service_id":"parcels","layer_id":0,"include_geometry":true,"output_crs":"urn:ogc:def:crs:EPSG::3857"}"""));
        Assert.True(urnResult.Ok);
        Assert.Equal(3857, capturedFs?.OutSR);

        var unsupportedResult = await fsToolkit.InvokeAsync(
            "honua_query_features",
            Parse("""{"service_id":"parcels","layer_id":0,"include_geometry":true,"output_crs":"CUSTOM:LOCAL"}"""));
        Assert.False(unsupportedResult.Ok);
        Assert.Contains("CUSTOM:LOCAL", unsupportedResult.Error?.Message, StringComparison.Ordinal);
    }

    private static IReadOnlyDictionary<string, JsonElement> Parse(string json)
        => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;
}
