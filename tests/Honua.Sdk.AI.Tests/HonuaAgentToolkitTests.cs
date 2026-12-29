// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.AI.Extensions;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.GeoServices.Portal.Models;
using Honua.Sdk.Processes;
using Honua.Sdk.Processes.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaAgentToolkitTests
{
    [Fact]
    public async Task Toolkit_QueryFeaturesAndDescribeLayer_WorkViaDirectAndAIFunction()
    {
        var fs = new Mock<IHonuaFeatureServerClient>();
        fs.Setup(c => c.QueryAsync("parcels", 0, It.IsAny<FeatureServerQueryParams>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureServerQueryResponse
            {
                ObjectIdFieldName = "objectid",
                Features =
                [
                    new FeatureServerFeature
                    {
                        Attributes = new Dictionary<string, JsonElement>
                        {
                            ["objectid"] = JsonElement.Parse("1"),
                            ["apn"] = JsonElement.Parse("\"APN-100\""),
                            ["api_token"] = JsonElement.Parse("\"kept\""),
                        },
                    },
                ],
            });
        fs.Setup(c => c.GetLayerInfoAsync("parcels", 0, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureServerLayerInfo { Id = 0, Name = "Parcels", GeometryType = "esriGeometryPolygon" });

        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients
        {
            TargetOrigin = new Uri("https://gis.example.com"),
            FeatureServerClient = fs.Object,
        });

        var aiFunctions = toolkit.GetAIFunctions();
        Assert.Equal(
            ["honua_query_features", "honua_describe_layer", "honua_list_services", "honua_list_layers", "honua_layer_count", "honua_layer_statistics"],
            aiFunctions.Select(f => f.Name));

        var queryFn = Assert.Single(aiFunctions, f => f.Name == "honua_query_features");
        var aiResult = await queryFn.InvokeAsync(new AIFunctionArguments
        {
            ["service_id"] = "parcels",
            ["layer_id"] = 0,
            ["where"] = "objectid = 1",
        });

        var envelope = Assert.IsType<JsonElement>(aiResult);
        Assert.True(envelope.GetProperty("ok").GetBoolean());
        var attrs = envelope.GetProperty("data").GetProperty("features")[0].GetProperty("attributes");
        Assert.Equal("APN-100", attrs.GetProperty("apn").GetString());
        Assert.Equal("kept", attrs.GetProperty("api_token").GetString());

        var describe = await toolkit.InvokeAsync("honua_describe_layer", ParseArgs("""{"service_id":"parcels","layer_id":0}"""));
        Assert.True(describe.Ok);
        Assert.Equal("Parcels", describe.Data!.Value.GetProperty("name").GetString());
    }

    [Theory]
    [InlineData("authorization_date")]
    [InlineData("secretary")]
    [InlineData("token_count")]
    [InlineData("credential_type")]
    [InlineData("roadsname")]
    public async Task Toolkit_QueryFeatures_ReturnsEveryDataColumn(string column)
    {
        var featureServer = new Mock<IHonuaFeatureServerClient>();
        featureServer
            .Setup(client => client.QueryAsync("staff", 0, It.IsAny<FeatureServerQueryParams>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureServerQueryResponse
            {
                Features =
                [
                    new FeatureServerFeature
                    {
                        Attributes = new Dictionary<string, JsonElement> { [column] = JsonElement.Parse("\"kept\"") },
                    },
                ],
            });
        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients
        {
            TargetOrigin = new Uri("https://gis.example.com"),
            FeatureServerClient = featureServer.Object,
        });

        var result = await toolkit.InvokeAsync("honua_query_features", ParseArgs("""{"service_id":"staff","layer_id":0,"where":"1=1"}"""));

        var attributes = result.Data!.Value.GetProperty("features")[0].GetProperty("attributes");
        Assert.True(attributes.TryGetProperty(column, out var value), $"Column '{column}' was dropped from the result.");
        Assert.Equal("kept", value.GetString());
    }

    [Fact]
    public async Task Toolkit_ScenesAndPortalSearch_ReturnDeterministicEnvelopes()
    {
        var toolkit = CreateFullToolkit();
        Assert.Equal(7, toolkit.ToMcpTools().Count);
        Assert.Equal(7, toolkit.ToOpenAiTools().Count);
        Assert.Equal(7, toolkit.ToAnthropicTools().Count);

        var sceneList = await toolkit.InvokeAsync("honua_list_scenes");
        Assert.True(sceneList.Ok);
        Assert.Equal("maui-3d", sceneList.Data!.Value.GetProperty("scenes")[0].GetProperty("id").GetString());

        var resolved = await toolkit.InvokeAsync("honua_resolve_scene", ParseArgs("""{"scene_id":"maui-3d"}"""));
        Assert.True(resolved.Ok);
        Assert.Contains("tileset.json", resolved.Data!.Value.GetProperty("tilesetUrl").GetString(), StringComparison.Ordinal);
        Assert.True(resolved.Data!.Value.GetProperty("endpoints")[0].GetProperty("requiresAuthentication").GetBoolean());

        var search = await toolkit.InvokeAsync("honua_portal_search", ParseArgs("""{"query":"parcels"}"""));
        Assert.True(search.Ok);
        Assert.Equal("item-1", search.Data!.Value.GetProperty("results")[0].GetProperty("id").GetString());
    }

    [Fact]
    public async Task Toolkit_ProcessesAndAdminDiagnostics_ReturnDeterministicEnvelopes()
    {
        var toolkit = CreateFullToolkit();

        var procs = await toolkit.InvokeAsync("honua_gp_list_processes");
        Assert.True(procs.Ok);
        Assert.Equal("geometry.buffer", procs.Data!.Value.GetProperty("processes")[0].GetProperty("id").GetString());

        var exec = await toolkit.InvokeAsync("honua_gp_execute", ParseArgs("""{"process_id":"geometry.buffer","inputs":{"distance":10},"confirmation_token":"ok-token"}"""));
        Assert.True(exec.Ok);
        Assert.Equal("job-9", exec.Data!.Value.GetProperty("jobId").GetString());

        var diag = await toolkit.InvokeAsync("honua_admin_diagnostics", ParseArgs("""{"limit":10}"""));
        Assert.True(diag.Ok);
        Assert.Equal("healthy", diag.Data!.Value.GetProperty("operateStatus").GetString());
        Assert.Equal(1, diag.Data!.Value.GetProperty("activeFindingsCount").GetInt32());
    }

    private static HonuaAgentToolkit CreateFullToolkit()
    {
        var scenes = new Mock<IHonuaSceneClient>();
        scenes.Setup(c => c.ListScenesAsync(It.IsAny<HonuaSceneListRequest?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new HonuaSceneSummary { Id = "maui-3d", Name = "Maui 3D", Capabilities = ["3d-tiles"] }]);
        scenes.Setup(c => c.ResolveSceneAsync("maui-3d", It.IsAny<HonuaSceneResolveRequest?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HonuaSceneResolution
            {
                SceneId = "maui-3d",
                TilesetUrl = new Uri("https://gis.example.com/scenes/maui/tileset.json"),
                Endpoints = [new HonuaSceneEndpoint { Kind = "tileset", Format = "3d-tiles", Url = new Uri("https://gis.example.com/scenes/maui/tileset.json"), RequiresAuthentication = true }],
            });

        var portal = new Mock<IHonuaPortalClient>();
        portal.Setup(c => c.SearchAsync(It.IsAny<PortalSearchRequest?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PortalSearchResponse
            {
                Query = "parcels",
                Total = 1,
                Start = 1,
                Num = 1,
                Results = [new PortalSharingItem { Id = "item-1", Title = "Parcels", Type = "Feature Service", Owner = "alice", Access = "org" }],
            });

        var processes = new Mock<IHonuaProcessesClient>();
        processes.Setup(c => c.ListProcessesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HonuaProcessList { Processes = [new HonuaProcessSummary { Id = "geometry.buffer", Title = "Buffer" }] });
        processes.Setup(c => c.ExecuteSyncAsync("geometry.buffer", It.IsAny<IReadOnlyDictionary<string, JsonElement>>(), It.IsAny<TimeSpan>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HonuaProcessExecutionResponse(
                new HonuaProcessResults { Outputs = new Dictionary<string, JsonElement> { ["result"] = JsonElement.Parse("{\"area\":42}") } },
                ReadOnlyMemory<byte>.Empty,
                "application/json",
                new HonuaProcessJobStatus { JobId = "job-9", ProcessId = "geometry.buffer", Status = "successful" }));

        var adminOps = new Mock<IHonuaAdminOpsClient>();
        adminOps.Setup(c => c.GetOperateStatusAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new OperateStatusResponse { Status = "healthy" });
        adminOps.Setup(c => c.GetOpsHealthAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new OpsHealthSnapshotResponse { OverallStatus = "Healthy" });
        adminOps.Setup(c => c.ListFindingsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OpsFindingsListResponse { Findings = [new OpsFindingResponse { Id = "f-1", Rule = "db.pool", Severity = "Warning", Title = "Pool warm" }] });

        var adminObs = new Mock<IHonuaAdminObservabilityClient>();
        adminObs.Setup(c => c.GetRecentErrorsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new RecentError { CorrelationId = "corr-1", Path = "/api/v1/test", StatusCode = 500 }]);

        return new HonuaAgentToolkit(
            new HonuaAgentClients
            {
                TargetOrigin = new Uri("https://gis.example.com"),
                SceneClient = scenes.Object,
                PortalClient = portal.Object,
                ProcessesClient = processes.Object,
                AdminOpsClient = adminOps.Object,
                AdminObservabilityClient = adminObs.Object,
            },
            new HonuaAgentToolkitOptions
            {
                Policy = new HonuaAgentSafetyPolicy { AllowMutations = true, ConfirmationHandler = (request, _) => ValueTask.FromResult(request.ConfirmationToken == "ok-token") },
            });
    }

    [Fact]
    public async Task Toolkit_SerializesFailureReceiptWithoutStackTraces()
    {
        var fs = new Mock<IHonuaFeatureServerClient>();
        fs.Setup(c => c.GetLayerInfoAsync("parcels", 99, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new FakeReceiptException(new HonuaFailureReceipt
            {
                TransportStatus = 429,
                Kind = HonuaFailureKind.Throttled,
                Code = "RATE_LIMITED",
                Retryable = true,
                RetryAfter = TimeSpan.FromSeconds(12),
                CorrelationId = "req-xyz",
                FieldErrors = [new HonuaFieldFailure { Path = "/layerId", Message = "Rate limit exceeded." }],
            }));

        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients
        {
            TargetOrigin = new Uri("https://gis.example.com"),
            FeatureServerClient = fs.Object,
        });
        var result = await toolkit.InvokeAsync("honua_describe_layer", ParseArgs("""{"service_id":"parcels","layer_id":99}"""));

        Assert.False(result.Ok);
        Assert.NotNull(result.Error);
        Assert.Equal("RATE_LIMITED", result.Error!.Code);
        Assert.Equal("throttled", result.Error.Kind);
        Assert.True(result.Error.Retryable);
        Assert.Equal(429, result.Error.TransportStatus);
        Assert.Equal(12, result.Error.RetryAfterSeconds);
        Assert.Equal("req-xyz", result.Error.CorrelationId);
        Assert.Single(result.Error.FieldErrors!);

        var json = result.ToJson();
        Assert.DoesNotContain("StackTrace", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("HonuaAgentToolkitTests", json, StringComparison.Ordinal);
    }

    [Fact]
    public void AddHonuaAI_RegistersToolkitAndSafetyPolicyInDi()
    {
        var services = new ServiceCollection();
        services.AddHonuaAI(o =>
        {
            o.TargetOrigin = new Uri("https://gis.example.com");
            o.Policy = new HonuaAgentSafetyPolicy { MaxFeatures = 123 };
        });

        using var provider = services.BuildServiceProvider();
        var toolkit = provider.GetRequiredService<HonuaAgentToolkit>();
        var policy = provider.GetRequiredService<HonuaAgentSafetyPolicy>();

        Assert.Equal(123, policy.MaxFeatures);
        Assert.Equal(new Uri("https://gis.example.com"), toolkit.TargetOrigin);
        Assert.Empty(toolkit.ListTools());
    }

    private static Dictionary<string, JsonElement> ParseArgs(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var map = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            map[prop.Name] = prop.Value.Clone();
        }

        return map;
    }

    internal sealed class FakeReceiptException : HonuaException
    {
        public FakeReceiptException()
        {
        }

        public FakeReceiptException(string message) : base(message)
        {
        }

        public FakeReceiptException(string message, Exception innerException) : base(message, innerException)
        {
        }

        public FakeReceiptException(HonuaFailureReceipt receipt) : base("Too many requests.")
        {
            FailureReceipt = receipt;
        }

        public override int? HttpStatus => FailureReceipt?.TransportStatus;

        public override HonuaFailureReceipt? FailureReceipt { get; }
    }
}
