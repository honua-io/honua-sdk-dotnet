// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.Processes;
using Honua.Sdk.Processes.Models;
using Moq;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaAgentParityToolsTests
{
    private static readonly Uri Origin = new("https://gis.example.com");

    [Fact]
    public async Task ListServices_UsesFeatureServerOrCatalogFallback()
    {
        var fs = new Mock<IHonuaFeatureServerClient>();
        fs.Setup(c => c.ListServicesAsync("utilities", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureServerServiceDirectory
            {
                Folders = ["sub"],
                Services = [new FeatureServerServiceSummary { Name = "utilities/water", Type = "FeatureServer" }],
            });

        var fsToolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = Origin, FeatureServerClient = fs.Object });
        var fsRes = await fsToolkit.InvokeAsync("honua_list_services", Args("""{"folder_name":"utilities"}"""));

        Assert.True(fsRes.Ok, fsRes.Error?.Message);
        Assert.Equal("utilities/water", fsRes.Data!.Value.GetProperty("services")[0].GetProperty("name").GetString());
        Assert.Equal("sub", fsRes.Data.Value.GetProperty("folders")[0].GetString());

        var catalog = new Mock<IHonuaCatalogClient>();
        catalog.Setup(c => c.ListServicesAsync(null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                new CatalogService { Id = "1", Name = "utilities/sewer", ServiceTypes = ["FeatureServer"] },
                new CatalogService { Id = "2", Name = "parcels", ServiceTypes = ["MapServer"] },
            ]);

        var catToolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = Origin, CatalogClient = catalog.Object });
        var catRes = await catToolkit.InvokeAsync("honua_list_services", Args("""{"folder_name":"utilities"}"""));

        Assert.True(catRes.Ok, catRes.Error?.Message);
        var entry = Assert.Single(catRes.Data!.Value.GetProperty("services").EnumerateArray());
        Assert.Equal("utilities/sewer", entry.GetProperty("name").GetString());
    }

    [Fact]
    public async Task ListLayers_ReturnsLayersAndTables()
    {
        var fs = new Mock<IHonuaFeatureServerClient>();
        fs.Setup(c => c.GetServiceInfoAsync("parcels", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureServerServiceInfo
            {
                Layers = [new FeatureServerLayerSummary { Id = 0, Name = "Parcels" }],
                Tables = [new FeatureServerLayerSummary { Id = 1, Name = "Owners" }],
            });

        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = Origin, FeatureServerClient = fs.Object });
        var result = await toolkit.InvokeAsync("honua_list_layers", Args("""{"service_id":"parcels"}"""));

        Assert.True(result.Ok, result.Error?.Message);
        Assert.Equal("Parcels", result.Data!.Value.GetProperty("layers")[0].GetProperty("name").GetString());
        Assert.Equal("Owners", result.Data.Value.GetProperty("tables")[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task LayerCount_ForwardsWhereAndBboxAndRejectsInvalidBbox()
    {
        FeatureServerQueryParams? captured = null;
        var fs = new Mock<IHonuaFeatureServerClient>();
        fs.Setup(c => c.QueryCountAsync("parcels", 0, It.IsAny<FeatureServerQueryParams>(), It.IsAny<CancellationToken>()))
            .Callback<string, int, FeatureServerQueryParams, CancellationToken>((_, _, p, _) => captured = p)
            .ReturnsAsync(42L);

        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = Origin, FeatureServerClient = fs.Object });
        var ok = await toolkit.InvokeAsync("honua_layer_count", Args("""{"service_id":"parcels","layer_id":0,"where":"status = 'open'","bbox":[-157,20,-156,21]}"""));

        Assert.True(ok.Ok, ok.Error?.Message);
        Assert.Equal(42L, ok.Data!.Value.GetProperty("count").GetInt64());
        Assert.Equal("status = 'open'", captured!.Where);
        Assert.Equal(4326, captured.InSR);
        Assert.Contains("\"xmin\":-157", captured.SpatialFilter!.Geometry!, StringComparison.Ordinal);

        var bad = await toolkit.InvokeAsync("honua_layer_count", Args("""{"service_id":"parcels","layer_id":0,"bbox":[1,2,3]}"""));
        Assert.False(bad.Ok);
        Assert.Equal("invalid_arguments", bad.Error!.Code);
        Assert.Contains("bbox", bad.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LayerStatistics_UsesQueryStatisticsWithoutBboxAndQueryAsyncWithBbox()
    {
        FeatureServerStatisticsParams? statsCaptured = null;
        FeatureServerQueryParams? queryCaptured = null;
        var fs = new Mock<IHonuaFeatureServerClient>();
        fs.Setup(c => c.QueryStatisticsAsync("parcels", 0, It.IsAny<FeatureServerStatisticsParams>(), It.IsAny<CancellationToken>()))
            .Callback<string, int, FeatureServerStatisticsParams, CancellationToken>((_, _, p, _) => statsCaptured = p)
            .ReturnsAsync(new FeatureServerQueryResponse
            {
                Features =
                [
                    new FeatureServerFeature
                    {
                        Attributes = new Dictionary<string, JsonElement>
                        {
                            ["zone"] = JsonSerializer.SerializeToElement("R1"),
                            ["total_area"] = JsonSerializer.SerializeToElement(500.0),
                        },
                    },
                ],
            });
        fs.Setup(c => c.QueryAsync("parcels", 0, It.IsAny<FeatureServerQueryParams>(), It.IsAny<CancellationToken>()))
            .Callback<string, int, FeatureServerQueryParams, CancellationToken>((_, _, p, _) => queryCaptured = p)
            .ReturnsAsync(new FeatureServerQueryResponse
            {
                Features =
                [
                    new FeatureServerFeature
                    {
                        Attributes = new Dictionary<string, JsonElement> { ["sum_area"] = JsonSerializer.SerializeToElement(100.0) },
                    },
                ],
            });

        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = Origin, FeatureServerClient = fs.Object });
        var grouped = await toolkit.InvokeAsync("honua_layer_statistics", Args("""{"service_id":"parcels","layer_id":0,"stats":[{"field":"area","statistic_type":"sum","out_field":"total_area"}],"group_by":["zone"],"where":"active = 1"}"""));

        Assert.True(grouped.Ok, grouped.Error?.Message);
        Assert.Equal("R1", grouped.Data!.Value.GetProperty("rows")[0].GetProperty("zone").GetString());
        Assert.Equal("zone", statsCaptured!.GroupByFieldsForStatistics);
        Assert.Contains("\"outStatisticFieldName\":\"total_area\"", statsCaptured.OutStatistics!, StringComparison.Ordinal);

        var withBbox = await toolkit.InvokeAsync("honua_layer_statistics", Args("""{"service_id":"parcels","layer_id":0,"stats":[{"field":"area","statistic_type":"sum"}],"bbox":[-157,20,-156,21]}"""));
        Assert.True(withBbox.Ok, withBbox.Error?.Message);
        Assert.Equal(4326, queryCaptured!.InSR);
        Assert.False(queryCaptured.ReturnGeometry);
        Assert.Contains("\"outStatisticFieldName\":\"sum_area\"", queryCaptured.OutStatistics!, StringComparison.Ordinal);

        var emptyStats = await toolkit.InvokeAsync("honua_layer_statistics", Args("""{"service_id":"parcels","layer_id":0,"stats":[]}"""));
        Assert.False(emptyStats.Ok);
        Assert.Equal("invalid_arguments", emptyStats.Error!.Code);
    }

    [Fact]
    public async Task GetJob_ReturnsOutputsOnSuccessAndNextStepOnTimeout()
    {
        var processes = new Mock<IHonuaProcessesClient>();
        processes.Setup(c => c.GetJobAsync("job-done", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HonuaProcessJobStatus { JobId = "job-done", ProcessId = "geometry.buffer", Status = "successful" });
        processes.Setup(c => c.GetJobResultsAsync("job-done", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HonuaProcessResults { Outputs = new Dictionary<string, JsonElement> { ["area"] = JsonSerializer.SerializeToElement(42) } });

        processes.Setup(c => c.GetJobAsync("job-slow", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HonuaProcessJobStatus { JobId = "job-slow", ProcessId = "geometry.buffer", Status = "running" });
        processes.Setup(c => c.WaitForTerminalAsync("job-slow", It.IsAny<TimeSpan>(), null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException("Timed out waiting for job-slow."));

        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = Origin, ProcessesClient = processes.Object });

        var done = await toolkit.InvokeAsync("honua_gp_get_job", Args("""{"job_id":"job-done"}"""));
        Assert.True(done.Ok, done.Error?.Message);
        Assert.Equal("successful", done.Data!.Value.GetProperty("status").GetString());
        Assert.Equal(42, done.Data.Value.GetProperty("outputs").GetProperty("area").GetInt32());

        var slow = await toolkit.InvokeAsync("honua_gp_get_job", Args("""{"job_id":"job-slow","timeout_seconds":1}"""));
        Assert.True(slow.Ok, slow.Error?.Message);
        Assert.Equal("running", slow.Data!.Value.GetProperty("status").GetString());
        Assert.Contains("Do not submit it a second time", slow.Data.Value.GetProperty("nextStep").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnknownArgument_SuggestsClosestValidName()
    {
        var fs = new Mock<IHonuaFeatureServerClient>(MockBehavior.Strict);
        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = Origin, FeatureServerClient = fs.Object });

        var result = await toolkit.InvokeAsync("honua_query_features", Args("""{"service_id":"parcels","layer_id":0,"wher":"1=1"}"""));

        Assert.False(result.Ok);
        Assert.Equal("invalid_arguments", result.Error!.Code);
        Assert.Contains("Did you mean 'where'?", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task QueryFeatures_EmptyPageWithExceededTransferLimit_OmitsNextOffset()
    {
        var fs = new Mock<IHonuaFeatureServerClient>();
        fs.Setup(c => c.QueryAsync("parcels", 0, It.IsAny<FeatureServerQueryParams>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureServerQueryResponse { ExceededTransferLimit = true, Features = [] });

        var toolkit = new HonuaAgentToolkit(new HonuaAgentClients { TargetOrigin = Origin, FeatureServerClient = fs.Object });
        var result = await toolkit.InvokeAsync("honua_query_features", Args("""{"service_id":"parcels","layer_id":0,"offset":10,"limit":5}"""));

        Assert.True(result.Ok, result.Error?.Message);
        Assert.False(result.Data!.Value.TryGetProperty("nextOffset", out _));
    }

    private static Dictionary<string, JsonElement> Args(string json)
        => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;
}
