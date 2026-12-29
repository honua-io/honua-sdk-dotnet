// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.AI.Mcp;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.GeoServices.Portal.Models;
using Honua.Sdk.Processes;
using Honua.Sdk.Processes.Models;
using Microsoft.Extensions.AI;
using Moq;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaAgentToolResultTests
{
    private const string LayerArguments = """{"service_id":"permits","layer_id":0}""";

    private const string PermitRow = """
        {
          "objectid": 1,
          "authorization_date": "2026-03-01",
          "secretary": "A. Kealoha",
          "token_count": 42,
          "credential_type": "contractor",
          "roadsname": "Bearer Avenue",
          "api_token": "a column like any other",
          "notes": "Basic Access2 to https://user:pw@gis.example.com/a?key=12"
        }
        """;

    private static readonly Uri Origin = new("https://gis.example.com");

    [Fact]
    public async Task Query_ReturnsEveryColumnUnchanged()
    {
        var row = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(PermitRow)!;
        var featureServer = new Mock<IHonuaFeatureServerClient>();
        featureServer.Setup(c => c.QueryAsync("permits", 0, It.IsAny<FeatureServerQueryParams>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureServerQueryResponse { Features = [new FeatureServerFeature { Attributes = row }] });
        var queryClient = new Mock<IHonuaFeatureQueryClient>();
        queryClient.Setup(c => c.QueryAsync(It.IsAny<FeatureQueryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureQueryResult { Features = [new FeatureRecord { Id = "1", Attributes = row }] });

        foreach (var clients in new HonuaAgentClients[]
        {
            new() { FeatureServerClient = featureServer.Object },
            new() { FeatureQueryClient = queryClient.Object },
        })
        {
            var data = await InvokeAsync(clients, "honua_query_features", LayerArguments);

            AssertSameJson(PermitRow, data.GetProperty("features")[0].GetProperty("attributes"));
        }
    }

    [Fact]
    public async Task DescribeLayer_ReturnsEveryFieldUnchanged()
    {
        var featureServer = new Mock<IHonuaFeatureServerClient>();
        featureServer.Setup(c => c.GetLayerInfoAsync("permits", 0, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureServerLayerInfo
            {
                Name = "Permits",
                Description = "Bearer Avenue permits",
                Fields = [new FeatureServerField { Name = "token_count", Type = "esriFieldTypeInteger", Alias = "Bearer tokens" }],
            });

        var data = await InvokeAsync(new() { FeatureServerClient = featureServer.Object }, "honua_describe_layer", LayerArguments);

        Assert.Equal("Bearer Avenue permits", data.GetProperty("description").GetString());
        var field = Assert.Single(data.GetProperty("fields").EnumerateArray());
        Assert.Equal("token_count", field.GetProperty("name").GetString());
        Assert.Equal("Bearer tokens", field.GetProperty("alias").GetString());
    }

    [Fact]
    public async Task DescribeLayer_SaysOnlyWhatTheSourceSays()
    {
        var featureServer = new Mock<IHonuaFeatureServerClient>();
        featureServer.Setup(c => c.GetLayerInfoAsync("permits", 0, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureServerLayerInfo { MaxRecordCount = 500, Extent = new() { SpatialReference = new() { Wkid = 102100, LatestWkid = 3857 } } });
        var descriptors = new Mock<IHonuaFeatureDescriptorClient>();
        descriptors.Setup(c => c.GetDescriptorAsync(It.IsAny<SourceDescriptor>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SourceDescriptor source, CancellationToken _) => source with { Schema = new SourceSchema { SpatialReference = "EPSG:26904" } });

        var viaFeatureServer = await InvokeAsync(new() { FeatureServerClient = featureServer.Object }, "honua_describe_layer", LayerArguments);
        var viaDescriptor = await InvokeAsync(new() { FeatureDescriptorClient = descriptors.Object }, "honua_describe_layer", LayerArguments);

        Assert.Equal((500, "EPSG:3857"), (viaFeatureServer.GetProperty("maxRecordCount").GetInt32(), viaFeatureServer.GetProperty("spatialReference").GetString()));
        Assert.Equal("EPSG:26904", viaDescriptor.GetProperty("spatialReference").GetString());
        Assert.False(viaDescriptor.TryGetProperty("maxRecordCount", out var invented) && invented.ValueKind == JsonValueKind.Number);
    }

    [Theory]
    [InlineData("1e300")]
    [InlineData("1e12")]
    [InlineData("4000000")]
    public async Task ProcessTimeoutOutOfRange_IsAnErrorResult(string timeout)
    {
        var toolkit = new HonuaAgentToolkit(
            new() { ProcessesClient = new Mock<IHonuaProcessesClient>().Object, TargetOrigin = Origin },
            new HonuaAgentToolkitOptions { Policy = new() { AllowMutations = true, RequireConfirmationForMutations = false } });

        var result = await toolkit.InvokeAsync("honua_gp_execute", JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(
            $$"""{"process_id":"a","inputs":{},"timeout_seconds":{{timeout}}}"""));

        Assert.False(result.Ok);
        Assert.Equal("invalid_arguments", result.Error!.Code);
        Assert.Contains("timeout_seconds", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FinishedProcessWithALargeAnswer_IsASuccess()
    {
        var processes = new Mock<IHonuaProcessesClient>();
        processes.Setup(c => c.ExecuteSyncAsync("a", It.IsAny<IReadOnlyDictionary<string, JsonElement>>(), It.IsAny<TimeSpan>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HonuaProcessExecutionResponse(
                new HonuaProcessResults { Outputs = new Dictionary<string, JsonElement> { ["row"] = JsonElement.Parse(PermitRow) } },
                ReadOnlyMemory<byte>.Empty,
                "application/json",
                null));

        var data = await InvokeAsync(
            new() { ProcessesClient = processes.Object },
            "honua_gp_execute",
            """{"process_id":"a","inputs":{}}""",
            new HonuaAgentSafetyPolicy { AllowMutations = true, RequireConfirmationForMutations = false, MaxResponseBytes = 64 });

        Assert.True(data.GetProperty("responseOmitted").GetBoolean());
        Assert.Equal("successful", data.GetProperty("status").GetString());
        Assert.Contains("Do not repeat", data.GetProperty("message").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ProcessOutputs_AreReturnedUnchanged()
    {
        var processes = new Mock<IHonuaProcessesClient>();
        processes.Setup(c => c.ExecuteSyncAsync("permits.summary", It.IsAny<IReadOnlyDictionary<string, JsonElement>>(), It.IsAny<TimeSpan>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HonuaProcessExecutionResponse(
                new HonuaProcessResults { Outputs = new Dictionary<string, JsonElement> { ["secretary"] = JsonElement.Parse(PermitRow) } },
                ReadOnlyMemory<byte>.Empty,
                "application/json",
                null));
        var policy = new HonuaAgentSafetyPolicy { AllowMutations = true, RequireConfirmationForMutations = false };

        var data = await InvokeAsync(
            new() { ProcessesClient = processes.Object },
            "honua_gp_execute",
            """{"process_id":"permits.summary","inputs":{}}""",
            policy);

        AssertSameJson(PermitRow, data.GetProperty("outputs").GetProperty("secretary"));
    }

    [Fact]
    public async Task BridgedToolData_IsReturnedUnchanged()
    {
        var returned = await InvokeBridgedToolAsync(new McpCallToolResult
        {
            Content = [new McpContentBlock { Type = "text", Text = PermitRow }],
            StructuredContent = JsonElement.Parse(PermitRow),
        });

        Assert.Equal(PermitRow, returned.GetProperty("content")[0].GetProperty("text").GetString());
        AssertSameJson(PermitRow, returned.GetProperty("structuredContent"));
    }

    [Fact]
    public async Task BridgedToolFailure_KeepsTheExplanationWithoutCredentials()
    {
        var returned = await InvokeBridgedToolAsync(new McpCallToolResult
        {
            IsError = true,
            Content =
            [
                new McpContentBlock { Type = "text", Text = "Layer 9 not found at https://gis.example.com/a?token=abc123" },
                new McpContentBlock { Type = "resource", Resource = JsonElement.Parse("""{"uri":"https://gis.example.com/a?token=abc123"}""") },
                new McpContentBlock { Type = "resource_link", Uri = "https://gis.example.com/a?token=abc123", Name = "https://gis.example.com/a?token=abc123", Title = "https://gis.example.com/a?token=abc123", Description = "https://gis.example.com/a?token=abc123" },
            ],
            StructuredContent = JsonElement.Parse("""{"reason":"Layer 9 not found","request":"/a?token=abc123"}"""),
        });

        Assert.True(returned.GetProperty("isError").GetBoolean());
        Assert.StartsWith("Layer 9 not found", returned.GetProperty("content")[0].GetProperty("text").GetString(), StringComparison.Ordinal);
        Assert.Equal("Layer 9 not found", returned.GetProperty("structuredContent").GetProperty("reason").GetString());
        Assert.DoesNotContain("abc123", returned.GetRawText(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConnectionDetails_AreReturnedWithoutCredentials()
    {
        var address = new Uri("https://gis.example.com/scenes/1/tileset.json?token=abc123");
        var scenes = new Mock<IHonuaSceneClient>();
        scenes.Setup(c => c.ResolveSceneAsync("1", It.IsAny<HonuaSceneResolveRequest?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HonuaSceneResolution
            {
                SceneId = "1",
                TilesetUrl = address,
                TerrainUrl = address,
                Endpoints = [new HonuaSceneEndpoint { Kind = "tileset", Format = "3d-tiles", Url = address }],
            });
        var portal = new Mock<IHonuaPortalClient>();
        portal.Setup(c => c.SearchAsync(It.IsAny<PortalSearchRequest?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PortalSearchResponse
            {
                Results = [new PortalSharingItem { Id = "1", Title = "Bearer Avenue permits", Url = address.AbsoluteUri }],
            });

        var scene = await InvokeAsync(new() { SceneClient = scenes.Object }, "honua_resolve_scene", """{"scene_id":"1"}""");
        var search = await InvokeAsync(new() { PortalClient = portal.Object }, "honua_portal_search", """{"query":"permits"}""");

        Assert.DoesNotContain("abc123", scene.GetRawText() + search.GetRawText(), StringComparison.Ordinal);
        Assert.StartsWith("https://gis.example.com/scenes/1/tileset.json?token=", scene.GetProperty("tilesetUrl").GetString(), StringComparison.Ordinal);
        Assert.Equal("Bearer Avenue permits", search.GetProperty("results")[0].GetProperty("title").GetString());
    }

    [Fact]
    public async Task AdminDiagnostics_AreReturnedWithoutCredentials()
    {
        var observability = new Mock<IHonuaAdminObservabilityClient>();
        observability.Setup(c => c.GetRecentErrorsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new RecentError { CorrelationId = "1", Path = "/rest/info?token=abc123", StatusCode = 500 }]);

        var data = await InvokeAsync(new() { AdminObservabilityClient = observability.Object }, "honua_admin_diagnostics", "{}");

        Assert.Equal("/rest/info?token=[REDACTED]", data.GetProperty("recentErrors")[0].GetProperty("path").GetString());
    }

    private static async Task<JsonElement> InvokeAsync(
        HonuaAgentClients clients,
        string toolName,
        string arguments,
        HonuaAgentSafetyPolicy? policy = null)
    {
        var toolkit = new HonuaAgentToolkit(
            clients with { TargetOrigin = Origin },
            new HonuaAgentToolkitOptions { Policy = policy ?? new HonuaAgentSafetyPolicy() });
        var result = await toolkit.InvokeAsync(toolName, JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(arguments));
        Assert.True(result.Ok, result.Error?.Message);
        return result.Data!.Value;
    }

    private static async Task<JsonElement> InvokeBridgedToolAsync(McpCallToolResult result)
    {
        var client = new Mock<IHonuaMcpClient>();
        client.Setup(c => c.CallToolAsync("permits", It.IsAny<JsonElement?>(), It.IsAny<CancellationToken>())).ReturnsAsync(result);
        var tool = new McpToolDefinition { Name = "permits", Annotations = JsonElement.Parse("""{"readOnlyHint":true}""") };

        return Assert.IsType<JsonElement>(await client.Object.ToAIFunction(tool).InvokeAsync(new AIFunctionArguments()));
    }

    private static void AssertSameJson(string expected, JsonElement actual)
        => Assert.True(JsonElement.DeepEquals(JsonElement.Parse(expected), actual), actual.GetRawText());
}
