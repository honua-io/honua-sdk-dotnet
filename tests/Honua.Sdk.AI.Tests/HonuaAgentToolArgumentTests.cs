// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.Processes;
using Honua.Sdk.Processes.Models;
using Moq;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaAgentToolArgumentTests
{
    private static readonly Uri Origin = new("https://gis.example.com");

    [Fact]
    public async Task MisspeltArgument_IsRefusedWithTheValidArguments()
    {
        var client = new Mock<IHonuaFeatureServerClient>(MockBehavior.Strict);

        var error = await RefusedAsync(
            new() { FeatureServerClient = client.Object },
            "honua_query_features",
            """{"service_id":"parcels","layer_id":0,"wher":"zone = 'R1'"}""");

        Assert.Contains("'wher'", error.Message, StringComparison.Ordinal);
        foreach (var valid in new[] { "service_id", "layer_id", "where", "fields", "include_geometry", "limit", "offset", "output_crs" })
        {
            Assert.Contains(valid, error.Message, StringComparison.Ordinal);
        }

        client.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("""{"service_id":"parcels"}""", "layer_id")]
    [InlineData("""{"service_id":"parcels","layer_id":null}""", "layer_id")]
    [InlineData("""{"service_id":7,"layer_id":0}""", "service_id")]
    [InlineData("""{"service_id":"parcels","layer_id":"0"}""", "layer_id")]
    [InlineData("""{"service_id":"parcels","layer_id":0.5}""", "layer_id")]
    [InlineData("""{"service_id":"parcels","layer_id":-1}""", "layer_id")]
    [InlineData("""{"service_id":"parcels","layer_id":0,"where":1}""", "where")]
    [InlineData("""{"service_id":"parcels","layer_id":0,"fields":"apn"}""", "fields")]
    [InlineData("""{"service_id":"parcels","layer_id":0,"fields":["apn",3]}""", "fields[1]")]
    [InlineData("""{"service_id":"parcels","layer_id":0,"include_geometry":"false"}""", "include_geometry")]
    [InlineData("""{"service_id":"parcels","layer_id":0,"limit":0}""", "limit")]
    [InlineData("""{"service_id":"parcels","layer_id":0,"out_fields":["apn"]}""", "out_fields")]
    [InlineData("""{"service_id":"parcels","layer_id":0,"return_geometry":true}""", "return_geometry")]
    [InlineData("""{"service_id":"parcels","layer_id":0,"out_sr":3857}""", "out_sr")]
    public async Task ArgumentsThatDoNotMatchTheSchema_AreRefusedBeforeARequest(string arguments, string named)
    {
        var client = new Mock<IHonuaFeatureServerClient>(MockBehavior.Strict);

        var error = await RefusedAsync(new() { FeatureServerClient = client.Object }, "honua_query_features", arguments);

        Assert.Contains($"'{named}'", error.Message, StringComparison.Ordinal);
        client.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task EveryProblemIsReportedAtOnce()
    {
        var error = await RefusedAsync(
            new() { FeatureServerClient = Mock.Of<IHonuaFeatureServerClient>() },
            "honua_query_features",
            """{"service_id":7,"wher":"1=1"}""");

        Assert.All(["'service_id'", "'layer_id'", "'wher'"], name => Assert.Contains(name, error.Message, StringComparison.Ordinal));
    }

    [Fact]
    public async Task InvalidWrite_IsRefusedBeforeApprovalIsAskedFor()
    {
        var approvals = 0;
        var policy = new HonuaAgentSafetyPolicy
        {
            AllowMutations = true,
            ConfirmationHandler = (_, _) =>
            {
                approvals++;
                return ValueTask.FromResult(true);
            },
        };

        await RefusedAsync(
            new() { ProcessesClient = new Mock<IHonuaProcessesClient>(MockBehavior.Strict).Object },
            "honua_gp_execute",
            """{"process_id":"geometry.buffer"}""",
            policy);

        Assert.Equal(0, approvals);
    }

    [Fact]
    public async Task NullForAnOptionalArgument_MeansNotGiven()
    {
        var result = await QueryAsync(FeatureServer(Rows(1)), """{"service_id":"parcels","layer_id":0,"where":null,"limit":null}""");

        Assert.True(result.GetProperty("ok").GetBoolean());
    }

    [Theory]
    [InlineData(""","limit":500""", 50, false, true)]
    [InlineData(""","limit":500""", 5, false, true)]
    [InlineData(""","limit":50""", 50, true, false)]
    [InlineData(""","limit":10""", 10, true, false)]
    [InlineData(""","limit":40""", 20, true, true)]
    [InlineData("", 50, true, true)]
    [InlineData("", 20, false, false)]
    public async Task ShortenedQuery_SaysWhichLimitWasApplied(string limit, int returned, bool moreExist, bool truncated)
    {
        var arguments = "{\"service_id\":\"parcels\",\"layer_id\":0" + limit + "}";
        var native = new Mock<IHonuaFeatureQueryClient>();
        native.Setup(c => c.QueryAsync(It.IsAny<FeatureQueryRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureQueryResult
            {
                HasMoreResults = moreExist,
                Features = Rows(returned).Select(row => new FeatureRecord { Attributes = row.Attributes! }).ToArray(),
            });

        foreach (var clients in new HonuaAgentClients[] { FeatureServer(Rows(returned), moreExist), new() { FeatureQueryClient = native.Object } })
        {
            var metadata = (await QueryAsync(clients, arguments)).GetProperty("metadata");

            Assert.Equal(truncated, metadata.TryGetProperty("truncated", out var flag) && flag.GetBoolean());
            Assert.Equal(truncated, metadata.TryGetProperty("appliedLimit", out var applied));
            if (truncated)
            {
                Assert.Equal(limit.Contains("40", StringComparison.Ordinal) ? 40 : 50, applied.GetInt32());
            }
        }
    }

    [Fact]
    public async Task ShortenedCatalogSearch_SaysWhichLimitWasApplied()
    {
        var catalog = new Mock<IHonuaCatalogClient>();
        catalog.Setup(c => c.SearchAsync(It.IsAny<CatalogQueryOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CatalogSearchResult { TotalCount = 900, NextOffset = 50 });

        var result = await InvokeAsync(new() { CatalogClient = catalog.Object }, "honua_portal_search", """{"query":"parcels","num":500}""", Limited);

        Assert.Equal(50, result.GetProperty("metadata").GetProperty("appliedLimit").GetInt32());
        Assert.True(result.GetProperty("metadata").GetProperty("truncated").GetBoolean());
    }

    [Fact]
    public async Task ProcessListWithAnotherPage_SaysThatItIsShortened()
    {
        var processes = new Mock<IHonuaProcessesClient>();
        processes.Setup(c => c.ListProcessesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HonuaProcessList { Links = [new HonuaProcessLink { Rel = "next", Href = "/processes?offset=10" }] });

        var result = await InvokeAsync(new() { ProcessesClient = processes.Object }, "honua_gp_list_processes", "{}", Limited);

        Assert.True(result.GetProperty("metadata").GetProperty("truncated").GetBoolean());
    }

    [Fact]
    public async Task ShortenedDiagnostics_ReportTheLimitOfEachList()
    {
        var clients = new HonuaAgentClients { AdminOpsClient = OpsWithSixtyFindings(), AdminObservabilityClient = RecordedErrors(30) };

        var metadata = (await InvokeAsync(clients, "honua_admin_diagnostics", """{"limit":5}""", Limited)).GetProperty("metadata");

        Assert.Equal("""{"findings":50,"recentErrors":5}""", metadata.GetProperty("appliedLimits").GetRawText());
    }

    [Fact]
    public async Task ShortenedDiagnostics_CountEveryFinding()
    {
        var result = await InvokeAsync(new() { AdminOpsClient = OpsWithSixtyFindings() }, "honua_admin_diagnostics", "{}", Limited);

        Assert.Equal(60, result.GetProperty("data").GetProperty("activeFindingsCount").GetInt32());
        Assert.Equal(50, result.GetProperty("data").GetProperty("findings").GetArrayLength());
        Assert.True(result.GetProperty("metadata").GetProperty("truncated").GetBoolean());
        Assert.Equal(50, result.GetProperty("metadata").GetProperty("appliedLimit").GetInt32());
    }

    private static IHonuaAdminObservabilityClient RecordedErrors(int recorded)
    {
        var observability = new Mock<IHonuaAdminObservabilityClient>();
        observability.Setup(c => c.GetRecentErrorsAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int? limit, CancellationToken _) => Enumerable.Range(1, recorded)
                .Take(limit ?? recorded)
                .Select(id => new RecentError { CorrelationId = $"{id}", Path = "/api", StatusCode = 500 })
                .ToArray());
        return observability.Object;
    }

    private static IHonuaAdminOpsClient OpsWithSixtyFindings()
    {
        var ops = new Mock<IHonuaAdminOpsClient>();
        ops.Setup(c => c.GetOperateStatusAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new OperateStatusResponse { Status = "degraded" });
        ops.Setup(c => c.GetOpsHealthAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new OpsHealthSnapshotResponse { OverallStatus = "Degraded" });
        ops.Setup(c => c.ListFindingsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(new OpsFindingsListResponse
        {
            Findings = Enumerable.Range(1, 60)
                .Select(id => new OpsFindingResponse { Id = $"{id}", Rule = "db.pool", Severity = "Warning", Title = "Pool warm" })
                .ToArray(),
        });

        return ops.Object;
    }

    [Theory]
    [InlineData("{}", 25, false)]
    [InlineData("{}", 26, true)]
    [InlineData("""{"limit":5}""", 5, false)]
    [InlineData("""{"limit":5}""", 26, true)]
    [InlineData("""{"limit":70}""", 60, true)]
    public async Task ShortenedRecentErrors_AreReported(string arguments, int recorded, bool shortened)
    {
        var result = await InvokeAsync(new() { AdminObservabilityClient = RecordedErrors(recorded) }, "honua_admin_diagnostics", arguments, Limited);

        var metadata = result.GetProperty("metadata");
        var returned = result.GetProperty("data").GetProperty("recentErrors").GetArrayLength();
        Assert.Equal(shortened, metadata.TryGetProperty("truncated", out _));
        Assert.Equal(shortened, metadata.TryGetProperty("appliedLimit", out var appliedLimit) && appliedLimit.GetInt32() == returned);
    }

    [Fact]
    public async Task RecentErrors_WithTheLargestLimit_AskForAPositiveNumber()
    {
        var observability = new Mock<IHonuaAdminObservabilityClient>();
        observability.Setup(c => c.GetRecentErrorsAsync(It.IsAny<int?>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);

        await InvokeAsync(
            new() { AdminObservabilityClient = observability.Object },
            "honua_admin_diagnostics",
            "{\"limit\":" + int.MaxValue + "}",
            new HonuaAgentSafetyPolicy { MaxFeatures = int.MaxValue });

        observability.Verify(c => c.GetRecentErrorsAsync(int.MaxValue, It.IsAny<CancellationToken>()));
    }

    [Theory]
    [InlineData("""{"service_id":"parcels","layer_id":1.0,"limit":2.0}""", "'layer_id'", "'limit'")]
    [InlineData("""{"service_id":"parcels","layer_id":9999999999,"offset":9999999999}""", "'layer_id'", "'offset'")]
    public async Task NumbersThatAreNoUsableInteger_AreAllNamed(string arguments, string first, string second)
    {
        var error = await RefusedAsync(new() { FeatureServerClient = Mock.Of<IHonuaFeatureServerClient>() }, "honua_query_features", arguments);

        Assert.Contains(first, error.Message, StringComparison.Ordinal);
        Assert.Contains(second, error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("9999999999")]
    [InlineData("99999999999999999999")]
    public async Task LimitBeyondEveryInteger_IsLoweredToTheMaximum(string limit)
    {
        var arguments = "{\"service_id\":\"parcels\",\"layer_id\":0,\"limit\":" + limit + "}";

        var result = await QueryAsync(FeatureServer(Rows(50)), arguments);

        Assert.Equal(50, result.GetProperty("metadata").GetProperty("appliedLimit").GetInt32());
    }

    [Theory]
    [InlineData("1e309")]
    [InlineData("-1e309")]
    public async Task NumberBeyondEveryDouble_IsRefusedBeforeApprovalIsAskedFor(string number)
    {
        var approvals = 0;
        var policy = new HonuaAgentSafetyPolicy
        {
            AllowMutations = true,
            ConfirmationHandler = (_, _) =>
            {
                approvals++;
                return ValueTask.FromResult(true);
            },
        };

        var error = await RefusedAsync(
            new() { ProcessesClient = new Mock<IHonuaProcessesClient>(MockBehavior.Strict).Object },
            "honua_gp_execute",
            "{\"process_id\":\"geometry.buffer\",\"inputs\":{},\"timeout_seconds\":" + number + "}",
            policy);

        Assert.Contains("'timeout_seconds'", error.Message, StringComparison.Ordinal);
        Assert.Contains("process_id (required)", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, approvals);
    }

    private static HonuaAgentSafetyPolicy Limited => new() { MaxFeatures = 50 };

    private static FeatureServerFeature[] Rows(int count) => Enumerable.Range(1, count)
        .Select(id => new FeatureServerFeature { Attributes = new Dictionary<string, JsonElement> { ["objectid"] = JsonSerializer.SerializeToElement(id) } })
        .ToArray();

    private static HonuaAgentClients FeatureServer(FeatureServerFeature[] rows, bool moreExist = false)
    {
        var client = new Mock<IHonuaFeatureServerClient>();
        client.Setup(c => c.QueryAsync("parcels", 0, It.IsAny<FeatureServerQueryParams>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FeatureServerQueryResponse { Features = rows, ExceededTransferLimit = moreExist });
        return new HonuaAgentClients { FeatureServerClient = client.Object };
    }

    private static Task<JsonElement> QueryAsync(HonuaAgentClients clients, string arguments)
        => InvokeAsync(clients, "honua_query_features", arguments, Limited);

    private static async Task<JsonElement> InvokeAsync(HonuaAgentClients clients, string tool, string arguments, HonuaAgentSafetyPolicy policy)
    {
        var toolkit = new HonuaAgentToolkit(clients with { TargetOrigin = Origin }, new HonuaAgentToolkitOptions { Policy = policy });
        var result = await toolkit.InvokeAsync(tool, JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(arguments));
        return result.ToJsonElement();
    }

    private static async Task<Models.HonuaToolErrorDetail> RefusedAsync(
        HonuaAgentClients clients,
        string tool,
        string arguments,
        HonuaAgentSafetyPolicy? policy = null)
    {
        var toolkit = new HonuaAgentToolkit(
            clients with { TargetOrigin = Origin },
            new HonuaAgentToolkitOptions { Policy = policy ?? new HonuaAgentSafetyPolicy() });
        var result = await toolkit.InvokeAsync(tool, JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(arguments));

        Assert.False(result.Ok);
        Assert.Equal("invalid_arguments", result.Error!.Code);
        Assert.Equal("validation", result.Error.Kind);
        return result.Error;
    }
}
