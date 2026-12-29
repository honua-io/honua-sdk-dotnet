// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Admin.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.Admin.Tests;

public sealed class HonuaAdminOpsClientTests
{
    private sealed class MinimalOpsClient : IHonuaAdminOpsClient;

    [Fact]
    public async Task GetOperateStatusAsync_ReadsStatusDomainsAndSlo()
    {
        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.Equal("/api/v1/operate/status", req.RequestUri!.PathAndQuery);
            return Task.FromResult(OpsTestPayloads.RawJson(OpsTestPayloads.OperateStatusJson));
        });

        var status = await client.GetOperateStatusAsync();

        Assert.Equal("1.0", status.SchemaVersion);
        Assert.Equal("degraded", status.Status);
        Assert.Single(status.Reasons);
        Assert.Equal(1, status.Domains.Deploys.AwaitingApproval);
        Assert.Equal("docker", status.Domains.Jobs.Substrate.Profile);
        Assert.Equal("closed", Assert.Single(status.Domains.Alerts.ChannelCircuits).State);
        Assert.Equal("finding-1", Assert.Single(status.Domains.Findings.Top).Id);
        Assert.True(status.Slo.Configured);
        Assert.Equal(0.9998, status.Slo.Availability?.Observed);
        Assert.False(status.Slo.NodeLocalRetainedTail.IsPlatformSli);
    }

    [Fact]
    public async Task GetOpsHealthAsync_ReadsSnapshotAndEvidencePosture()
    {
        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.Equal("/api/v1/admin/observability/ops-health", req.RequestUri!.PathAndQuery);
            return Task.FromResult(OpsTestPayloads.RawJson(OpsTestPayloads.OpsHealthSnapshotJson));
        });

        var health = await client.GetOpsHealthAsync();

        Assert.Equal("Healthy", health.OverallStatus);
        Assert.Equal("replica-a", health.TaskId);
        Assert.Equal("fresh", health.EvidencePosture?.Status);
        Assert.Equal("postgres", Assert.Single(health.Health!.Entries).Name);
        Assert.Equal("ogc-features", Assert.Single(health.ServingLatency!.Protocols).Protocol);
        Assert.Equal(2, health.Geoprocessing?.TotalActive);
        Assert.Equal("webhook", Assert.Single(health.AlertDispatch!.Channels).Channel);
        Assert.Equal("2026.1.0", health.Deploy?.PlatformRelease?.ReleaseVersion);
        Assert.Equal("ecs-prod", Assert.Single(health.ManagedTargets).TargetId);
        Assert.Equal(7, health.Database?.ActiveConnections);
        Assert.Equal(0.0, health.Database?.ErrorRate);
    }

    [Fact]
    public async Task GetOpsHealthAsync_NullDatabaseErrorRate_ReadsAsNull()
    {
        var payload = OpsTestPayloads.OpsHealthSnapshotJson.Replace(
            "\"cacheHitRatio\": 0.992,\n    \"errorRate\": 0.0",
            "\"cacheHitRatio\": 0.992,\n    \"errorRate\": null",
            StringComparison.Ordinal);
        Assert.NotEqual(OpsTestPayloads.OpsHealthSnapshotJson, payload);
        var client = TestHelpers.CreateClient(_ => Task.FromResult(OpsTestPayloads.RawJson(payload)));

        var health = await client.GetOpsHealthAsync();

        Assert.NotNull(health.Database);
        Assert.Null(health.Database.ErrorRate);
    }

    [Fact]
    public async Task GetOpsHealthHistoryAsync_NullVitalsErrorRate_ReadsAsNull()
    {
        var payload = OpsTestPayloads.OpsHealthHistoryJson.Replace(
            "\"cacheHitRatio\": 0.99,\n    \"errorRate\": 0.0",
            "\"cacheHitRatio\": 0.99,\n    \"errorRate\": null",
            StringComparison.Ordinal);
        Assert.NotEqual(OpsTestPayloads.OpsHealthHistoryJson, payload);
        var client = TestHelpers.CreateClient(_ => Task.FromResult(OpsTestPayloads.RawJson(payload)));

        var history = await client.GetOpsHealthHistoryAsync();

        Assert.Null(Assert.Single(history.Vitals).ErrorRate);
    }

    [Fact]
    public async Task GetOpsHealthHistoryAsync_FormatsQueryAndReadsSeries()
    {
        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Equal(HttpMethod.Get, req.Method);
            Assert.Equal(
                "/api/v1/admin/observability/ops-health/history?window=6h&resolution=5m&perReplica=true",
                req.RequestUri!.PathAndQuery);
            return Task.FromResult(OpsTestPayloads.RawJson(OpsTestPayloads.OpsHealthHistoryJson));
        });

        var history = await client.GetOpsHealthHistoryAsync(new OpsHealthHistoryQuery
        {
            Window = " 6h ",
            Resolution = "5m",
            PerReplica = true
        });

        Assert.Equal("5m", history.Resolution);
        Assert.True(history.PerReplica);
        Assert.Equal("grpc", Assert.Single(history.Latency).Protocol);
        Assert.Equal(1, Assert.Single(history.Vitals).GpQueueTotal);
        Assert.Equal(0.0, Assert.Single(history.Vitals).ErrorRate);
    }

    [Fact]
    public async Task ListAndGetFindingAsync_ReadsFindingsAndFiltersById()
    {
        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Equal("/api/v1/admin/observability/findings", req.RequestUri!.PathAndQuery);
            return Task.FromResult(OpsTestPayloads.RawJson(OpsTestPayloads.OpsFindingsListJson));
        });

        var list = await client.ListFindingsAsync();
        var found = await client.GetFindingAsync("finding-1");
        var missing = await client.GetFindingAsync("finding-999");

        Assert.Single(list.Findings);
        Assert.NotNull(found);
        Assert.Equal("PauseChannel", found.RecommendedAction?.Kind);
        Assert.Null(missing);
    }

    [Fact]
    public async Task ProposeFindingActionAsync_PostsOptionalBodyAndEscapesId()
    {
        string? sentBody = null;
        var client = TestHelpers.CreateClient(async req =>
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.Equal("/api/v1/admin/observability/findings/finding%3A1/propose", req.RequestUri!.PathAndQuery);
            sentBody = await req.Content!.ReadAsStringAsync();
            return OpsTestPayloads.RawJson(OpsTestPayloads.OpsFindingProposeJson);
        });

        var result = await client.ProposeFindingActionAsync(
            "finding:1",
            new OpsFindingProposeRequest { RootProvisioningOperationId = "root-op-9" });

        using var doc = JsonDocument.Parse(sentBody!);
        Assert.Equal("root-op-9", doc.RootElement.GetProperty("rootProvisioningOperationId").GetString());
        Assert.Equal("ProposalCreated", result.Status);
        Assert.Equal("prop-42", result.ProposalId);
    }

    [Fact]
    public async Task ProposeFindingActionAsync_WithoutBody_PostsEmptyPayload()
    {
        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Equal(HttpMethod.Post, req.Method);
            Assert.Equal("/api/v1/admin/observability/findings/finding-1/propose", req.RequestUri!.PathAndQuery);
            return Task.FromResult(OpsTestPayloads.RawJson(OpsTestPayloads.OpsFindingProposeJson));
        });

        var result = await client.ProposeFindingActionAsync("finding-1");
        Assert.Equal("prop-42", result.ProposalId);
    }

    [Fact]
    public async Task AutonomyPoliciesAndSettings_ReadAndPutPayloads()
    {
        var captured = new Dictionary<string, string>();
        var client = TestHelpers.CreateClient(async req =>
        {
            var key = $"{req.Method} {req.RequestUri!.PathAndQuery}";
            if (req.Content is not null)
            {
                captured[key] = await req.Content.ReadAsStringAsync();
            }

            return key switch
            {
                "GET /api/v1/admin/observability/autonomy/policies" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsAutonomyPolicyListJson),
                "GET /api/v1/admin/observability/autonomy/policies/alert.backlog" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsAutonomyPolicyJson),
                "PUT /api/v1/admin/observability/autonomy/policies/alert.backlog" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsAutonomyPolicyJson),
                "GET /api/v1/admin/observability/autonomy/settings" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsAutonomySettingsJson),
                "PUT /api/v1/admin/observability/autonomy/settings" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsAutonomySettingsJson),
                _ => TestHelpers.CreateErrorResponse(HttpStatusCode.NotFound, key)
            };
        });

        var list = await client.ListAutonomyPoliciesAsync();
        var single = await client.GetAutonomyPolicyAsync("alert.backlog");
        var updated = await client.PutAutonomyPolicyAsync("alert.backlog", new OpsAutonomyPolicyUpdateRequest
        {
            Mode = "AutoApply",
            MaxAutoActionsPerWindow = 2,
            WindowSeconds = 3600,
            MaxBlastRadius = 1,
            Reason = "Proven track record"
        });
        var settings = await client.GetAutonomySettingsAsync();
        var updatedSettings = await client.PutAutonomySettingsAsync(new OpsAutonomySettingsUpdateRequest
        {
            KillSwitchEnabled = true,
            Reason = "Maintenance freeze"
        });

        Assert.Single(list.Policies);
        Assert.Equal(5, single.TrackRecord.ProposalsRaised);
        Assert.Equal("AutoApply", updated.Mode);
        Assert.True(settings.KillSwitchEnabled);
        Assert.True(updatedSettings.KillSwitchEnabled);
        Assert.Contains("\"mode\":\"AutoApply\"", captured["PUT /api/v1/admin/observability/autonomy/policies/alert.backlog"], StringComparison.Ordinal);
        Assert.Contains("\"killSwitchEnabled\":true", captured["PUT /api/v1/admin/observability/autonomy/settings"], StringComparison.Ordinal);
    }

    [Fact]
    public void AddHonuaAdmin_RegistersIHonuaAdminOpsClient()
    {
        var services = new ServiceCollection();
        services.AddHonuaAdmin(o => o.BaseAddress = new Uri("https://ops.example.com"));
        using var provider = services.BuildServiceProvider();

        var opsClient = provider.GetRequiredService<IHonuaAdminOpsClient>();
        var adminClient = provider.GetRequiredService<IHonuaAdminClient>();

        Assert.IsType<HonuaAdminClient>(opsClient);
        Assert.IsAssignableFrom<IHonuaAdminOpsClient>(adminClient);
    }

    [Fact]
    public async Task MinimalOpsClient_DefaultInterfaceMembers_ThrowNotSupported()
    {
        IHonuaAdminOpsClient stub = new MinimalOpsClient();

        await Assert.ThrowsAsync<NotSupportedException>(() => stub.GetOperateStatusAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.GetOpsHealthAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.GetOpsHealthHistoryAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.ListFindingsAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.GetFindingAsync("f-1"));
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.ProposeFindingActionAsync("f-1"));
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.ListAutonomyPoliciesAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.GetAutonomyPolicyAsync("rule"));
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.PutAutonomyPolicyAsync("rule", new OpsAutonomyPolicyUpdateRequest()));
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.GetAutonomySettingsAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.PutAutonomySettingsAsync(new OpsAutonomySettingsUpdateRequest { KillSwitchEnabled = true }));
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.ListProposalsAsync());
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.GetProposalAsync("p-1"));
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.GetProposalApprovalReviewAsync("p-1"));
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.ApproveProposalAsync("p-1"));
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.RejectProposalAsync("p-1", new OpsProposalRejectRequest { Reason = "no" }));
        await Assert.ThrowsAsync<NotSupportedException>(() => stub.ListOperateEventsAsync());
    }

    [Fact]
    public async Task OperateShimRouteParity_EveryOperateRouteMapsToIHonuaAdminOpsClient()
    {
        var recorded = new HashSet<string>(StringComparer.Ordinal);
        IHonuaAdminOpsClient client = TestHelpers.CreateClient(req =>
        {
            var route = $"{req.Method.Method} {req.RequestUri!.AbsolutePath}";
            recorded.Add(route);
            return Task.FromResult(ResolveParityResponse(route));
        });

        await InvokeAllOperateRoutesAsync(client);

        string[] expectedOperateRoutes =
        [
            "GET /api/v1/operate/status",
            "GET /api/v1/admin/observability/ops-health",
            "GET /api/v1/admin/observability/ops-health/history",
            "GET /api/v1/admin/observability/findings",
            "POST /api/v1/admin/observability/findings/finding-1/propose",
            "GET /api/v1/admin/observability/autonomy/policies",
            "GET /api/v1/admin/observability/autonomy/policies/alert.backlog",
            "PUT /api/v1/admin/observability/autonomy/policies/alert.backlog",
            "GET /api/v1/admin/observability/autonomy/settings",
            "PUT /api/v1/admin/observability/autonomy/settings",
            "GET /api/v1/admin/proposals",
            "GET /api/v1/admin/proposals/prop-42",
            "GET /api/v1/admin/proposals/prop-42/approval-review",
            "POST /api/v1/admin/proposals/prop-42/approve",
            "POST /api/v1/admin/proposals/prop-42/reject",
            "GET /api/v1/admin/observability/events"
        ];

        foreach (var route in expectedOperateRoutes)
        {
            Assert.Contains(route, recorded);
        }
    }

    private static async Task InvokeAllOperateRoutesAsync(IHonuaAdminOpsClient client)
    {
        await client.GetOperateStatusAsync();
        await client.GetOpsHealthAsync();
        await client.GetOpsHealthHistoryAsync();
        await client.ListFindingsAsync();
        await client.ProposeFindingActionAsync("finding-1");
        await client.ListAutonomyPoliciesAsync();
        await client.GetAutonomyPolicyAsync("alert.backlog");
        await client.PutAutonomyPolicyAsync("alert.backlog", new OpsAutonomyPolicyUpdateRequest { Mode = "ProposeOnly" });
        await client.GetAutonomySettingsAsync();
        await client.PutAutonomySettingsAsync(new OpsAutonomySettingsUpdateRequest { KillSwitchEnabled = false });
        await client.ListProposalsAsync();
        await client.GetProposalAsync("prop-42");
        await client.GetProposalApprovalReviewAsync("prop-42");
        await client.ApproveProposalAsync("prop-42");
        await client.RejectProposalAsync("prop-42", new OpsProposalRejectRequest { Reason = "Reviewed" });
        await client.ListOperateEventsAsync();
    }

    private static HttpResponseMessage ResolveParityResponse(string route) => route switch
    {
        "GET /api/v1/operate/status" => OpsTestPayloads.RawJson(OpsTestPayloads.OperateStatusJson),
        "GET /api/v1/admin/observability/ops-health" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsHealthSnapshotJson),
        "GET /api/v1/admin/observability/ops-health/history" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsHealthHistoryJson),
        "GET /api/v1/admin/observability/findings" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsFindingsListJson),
        "POST /api/v1/admin/observability/findings/finding-1/propose" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsFindingProposeJson),
        "GET /api/v1/admin/observability/autonomy/policies" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsAutonomyPolicyListJson),
        "GET /api/v1/admin/observability/autonomy/policies/alert.backlog" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsAutonomyPolicyJson),
        "PUT /api/v1/admin/observability/autonomy/policies/alert.backlog" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsAutonomyPolicyJson),
        "GET /api/v1/admin/observability/autonomy/settings" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsAutonomySettingsJson),
        "PUT /api/v1/admin/observability/autonomy/settings" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsAutonomySettingsJson),
        "GET /api/v1/admin/proposals" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsProposalListJson),
        "GET /api/v1/admin/proposals/prop-42" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsProposalDetailJson),
        "GET /api/v1/admin/proposals/prop-42/approval-review" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsProposalHumanReviewJson),
        "POST /api/v1/admin/proposals/prop-42/approve" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsProposalDetailJson),
        "POST /api/v1/admin/proposals/prop-42/reject" => OpsTestPayloads.RawJson(OpsTestPayloads.OpsProposalDetailJson),
        "GET /api/v1/admin/observability/events" => OpsTestPayloads.RawJson(OpsTestPayloads.OperateEventPageJson),
        _ => TestHelpers.CreateErrorResponse(HttpStatusCode.NotFound, route)
    };
}
