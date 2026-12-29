// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Extensions;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Admin.Tests.Fixtures;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.Admin.Tests;

public sealed class AdminAlertsWebhooksSchedulesTests
{
    private const string ObservabilityEventJson = """
        {"eventId":901,"ruleId":44,"serviceId":"fleet","layerId":0,"objectId":5,"triggerType":"enter","severity":"critical","occurredAt":"2026-11-01T00:00:00Z","incidentStatus":"active","incidentDurationMs":1200,"lifecycleStatus":"acknowledged","acknowledgedBy":"mike","resourceRef":"fleet/0/5"}
        """;

    private const string ObservabilityPageJson = """
        {"items":[{"eventId":901,"ruleId":44,"serviceId":"fleet","layerId":0,"objectId":5,"triggerType":"enter","severity":"critical","occurredAt":"2026-11-01T00:00:00Z","incidentStatus":"active","incidentDurationMs":1200,"lifecycleStatus":"open","resourceRef":"fleet/0/5"}],"nextCursor":"next-1"}
        """;

    private const string PublicationsListJson = """
        {"success":true,"data":{"items":[{"publicationId":"pub-nightly","packageId":"pkg-etl","packageVersion":2,"packageHash":"abc","target":"Schedule","status":"Active","schedule":{"cronExpression":"0 2 * * *","timeZone":"UTC","enabled":true},"eligibility":{"isValid":true,"failures":[],"warnings":[]},"createdAt":"2026-11-01T00:00:00Z","provenance":{}},{"publicationId":"pub-job","packageId":"pkg-etl","packageVersion":2,"packageHash":"abc","target":"Job","status":"Active","eligibility":{"isValid":true,"failures":[],"warnings":[]},"createdAt":"2026-11-01T00:00:00Z","provenance":{}}]}}
        """;

    private const string PublicationRunJson = """
        {"success":true,"data":{"publicationId":"pub-nightly","packageId":"pkg-etl","packageVersion":2,"target":"Schedule","jobId":"job-42","workflowRunId":"run-99","provenance":{}}}
        """;

    [Fact]
    public async Task AlertZoneAndRuleExtendedEndpoints_VerifyWireContracts()
    {
        var seen = new List<string>();
        var client = TestHelpers.CreateClient(request =>
        {
            seen.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
            return Task.FromResult(RouteAlertRuleResponse(request.RequestUri.AbsolutePath));
        });

        var zone = await client.GetAlertZoneAsync(12);
        var rule = await client.GetAlertRuleAsync(44);
        var test = await client.TestAlertRuleAsync(new AlertRuleTestRequest
        {
            Rule = new AlertRuleRequest { ServiceId = "fleet", LayerId = 0, RuleName = "Geofence", TriggerType = "enter", Channels = ["webhook"] },
        });
        var disabled = await client.SetAlertRuleEnabledAsync(44, new AlertRuleEnabledRequest { Enabled = false });
        var health = await client.GetAlertRuleHealthAsync(44);
        var events = await client.ListAlertRuleEventsAsync(44, new AlertRuleEventsQuery { Status = "open", Limit = 25, Before = "cur-1" });

        Assert.Equal("Port", zone.ZoneName);
        Assert.Equal("Geofence", rule.RuleName);
        Assert.True(test.IsValid);
        Assert.False(disabled.IsActive);
        Assert.Equal(2, health.ActiveIncidentCount);
        Assert.Equal("cur-2", events.NextCursor);
        Assert.Equal(
            [
                "GET /api/v1/admin/alerts/zones/12",
                "GET /api/v1/admin/alerts/rules/44",
                "POST /api/v1/admin/alerts/rules/test",
                "PUT /api/v1/admin/alerts/rules/44/enabled",
                "GET /api/v1/admin/alerts/rules/44/health",
                "GET /api/v1/admin/alerts/rules/44/events?status=open&limit=25&before=cur-1",
            ],
            seen);
    }

    [Fact]
    public async Task ObservabilityAlertsLifecycle_SendsFiltersBodyAndIdempotencyHeader()
    {
        var seen = new List<string>();
        var idempotencyHeaders = new List<string?>();

        var client = TestHelpers.CreateClient(async request =>
        {
            seen.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
            idempotencyHeaders.Add(request.Headers.TryGetValues("Idempotency-Key", out var vals) ? string.Join(",", vals) : null);
            if (request.Method == HttpMethod.Post)
            {
                var rawBody = await request.Content!.ReadAsStringAsync();
                Assert.DoesNotContain("idempotencyKey", rawBody, StringComparison.OrdinalIgnoreCase);
            }

            var json = request.RequestUri.AbsolutePath == "/api/v1/admin/observability/alerts" ? ObservabilityPageJson : ObservabilityEventJson;
            return RawJson(json);
        });

        var page = await client.ListObservabilityAlertsAsync(new ObservabilityAlertsQuery { ServiceId = "fleet", Severities = ["critical", "warning"], PageSize = 20 });
        var single = await client.GetObservabilityAlertAsync(901);
        var ack = await client.AcknowledgeObservabilityAlertAsync(901, new ObservabilityAlertActionRequest { Note = "Investigating", IdempotencyKey = "ack-1" });
        var sup = await client.SuppressObservabilityAlertAsync(901, new ObservabilityAlertSuppressRequest { SuppressUntil = DateTimeOffset.Parse("2026-11-02T00:00:00Z"), Note = "Maintenance", IdempotencyKey = "sup-1" });
        var res = await client.ResolveObservabilityAlertAsync(901, new ObservabilityAlertActionRequest { Note = "Fixed", IdempotencyKey = "res-1" });

        Assert.Equal("next-1", page.NextCursor);
        Assert.Equal(901, single.EventId);
        Assert.Equal("mike", ack.AcknowledgedBy);
        Assert.Equal(901, sup.EventId);
        Assert.Equal(901, res.EventId);
        Assert.Equal([null, null, "ack-1", "sup-1", "res-1"], idempotencyHeaders);
        Assert.Contains("severity=critical%2Cwarning", seen[0], StringComparison.Ordinal);
        Assert.Equal("POST /api/v1/admin/observability/alerts/901/resolve", seen[4]);
    }

    [Fact]
    public async Task WebhookChannelsFacet_ListsPausesResumesAndRedrivesDeadLetters()
    {
        var seen = new List<string>();
        IHonuaAdminWebhookChannelsClient channels = TestHelpers.CreateClient(request =>
        {
            seen.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
            return Task.FromResult(RouteWebhookChannelResponse(request.RequestUri.AbsolutePath));
        });

        var list = await channels.ListAlertChannelsAsync();
        var paused = await channels.PauseAlertChannelAsync(AlertChannelIdentifiers.Webhook);
        var resumed = await channels.ResumeAlertChannelAsync(AlertChannelIdentifiers.Webhook);
        var redriven = await channels.RedriveAlertDeadLettersAsync(maxCount: 50);

        Assert.Equal(2, list.Count);
        Assert.True(paused.Paused);
        Assert.False(resumed.Paused);
        Assert.Equal(7, redriven.Redriven);
        Assert.Equal(
            [
                "GET /api/v1/admin/alerts/channels",
                "POST /api/v1/admin/alerts/channels/webhook/pause",
                "POST /api/v1/admin/alerts/channels/webhook/resume",
                "POST /api/v1/admin/alerts/dispatch/redrive?maxCount=50",
            ],
            seen);
    }

    [Fact]
    public async Task SchedulesFacet_PublishesListsTogglesRunsAndDeletesScheduledWorkflows()
    {
        var seen = new List<string>();
        var payloads = new List<string>();

        IHonuaAdminSchedulesClient schedules = TestHelpers.CreateClient(async request =>
        {
            seen.Add($"{request.Method} {request.RequestUri!.PathAndQuery}");
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync();
            if (body is not null) payloads.Add(body);
            return RouteScheduleResponse(request.Method, request.RequestUri.AbsolutePath, body);
        });

        var scheduledOnly = await schedules.ListScheduledWorkflowPublicationsAsync();
        var published = await schedules.PublishScheduledWorkflowAsync(new PublishWorkflowScheduleRequest
        {
            PackageId = "pkg-etl",
            PackageVersion = 2,
            PublicationId = "pub-nightly",
            Schedule = new WorkflowSchedule { CronExpression = "0 2 * * *", TimeZone = "UTC", Enabled = true },
        });
        var paused = await schedules.PauseWorkflowPublicationAsync("pub-nightly");
        var resumed = await schedules.ResumeWorkflowPublicationAsync("pub-nightly");
        var run = await schedules.RunWorkflowPublicationAsync("pub-nightly", new RunWorkflowPublicationRequest
        {
            IdempotencyKey = "run-key-1",
            Parameters = new Dictionary<string, string> { ["region"] = "west" },
        });
        var deleted = await schedules.DeleteWorkflowPublicationAsync("pub-nightly");

        Assert.Equal("pub-nightly", Assert.Single(scheduledOnly).PublicationId);
        Assert.Equal(WorkflowPublicationTarget.Schedule, published.Target);
        Assert.Equal(WorkflowPublicationStatus.Disabled, paused.Status);
        Assert.Equal(WorkflowPublicationStatus.Active, resumed.Status);
        Assert.Equal("job-42", run.JobId);
        Assert.Equal("pub-nightly", deleted.PublicationId);
        Assert.Contains("\"target\":\"Schedule\"", payloads[0], StringComparison.Ordinal);
        Assert.Contains("\"status\":\"Disabled\"", payloads[1], StringComparison.Ordinal);
        Assert.Contains("\"status\":\"Active\"", payloads[2], StringComparison.Ordinal);
        Assert.Equal("DELETE /api/v1/console/workflow-publications/pub-nightly", seen[5]);
    }

    [Fact]
    public void AddHonuaAdmin_RegistersAlertsWebhookChannelsAndSchedulesFacets()
    {
        var services = new ServiceCollection();
        services.AddHonuaAdmin(o =>
        {
            o.BaseAddress = new Uri("https://honua.example");
            o.ApiKey = "secret";
        });
        using var provider = services.BuildServiceProvider();

        Assert.IsType<HonuaAdminClient>(provider.GetRequiredService<IHonuaAdminAlertsClient>());
        Assert.IsType<HonuaAdminClient>(provider.GetRequiredService<IHonuaAdminWebhookChannelsClient>());
        Assert.IsType<HonuaAdminClient>(provider.GetRequiredService<IHonuaAdminSchedulesClient>());

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaAdmin(o => o.BaseAddress = null));
    }

    private static HttpResponseMessage RouteAlertRuleResponse(string path) => path switch
    {
        "/api/v1/admin/alerts/zones/12" => RawJson("""{"success":true,"data":{"zoneId":12,"serviceId":"fleet","zoneName":"Port","wkt":"POLYGON((0 0,1 0,1 1,0 0))","srid":4326,"metadata":{},"isActive":true}}"""),
        "/api/v1/admin/alerts/rules/44" => RawJson("""{"success":true,"data":{"ruleId":44,"serviceId":"fleet","layerId":0,"zoneId":12,"ruleName":"Geofence","triggerType":"enter","conditionsJson":"{}","cooldownSeconds":60,"severity":"critical","editionRequired":"pro","channels":["webhook"],"isActive":true}}"""),
        "/api/v1/admin/alerts/rules/test" => RawJson("""{"success":true,"data":{"isValid":true,"errors":[],"warnings":[],"deliveryChannels":[{"channel":"webhook","status":"configured","isAllowed":true,"isConfigured":true,"message":"Ready"}],"evaluatedAt":"2026-11-01T00:00:00Z"}}"""),
        "/api/v1/admin/alerts/rules/44/enabled" => RawJson("""{"success":true,"data":{"ruleId":44,"serviceId":"fleet","layerId":0,"ruleName":"Geofence","triggerType":"enter","conditionsJson":"{}","cooldownSeconds":60,"severity":"critical","editionRequired":"pro","channels":["webhook"],"isActive":false}}"""),
        "/api/v1/admin/alerts/rules/44/health" => RawJson("""{"success":true,"data":{"ruleId":44,"activeIncidentCount":2,"recentTriggerCount":5,"coolingDownFeatureCount":1,"deliveryFailureCount":0,"deadLetterCount":1,"linkedEventIds":[900],"deliveryChannels":[{"channel":"webhook","status":"configured","pendingCount":0,"processingCount":0,"deliveredCount":5,"failedCount":0,"deadLetterCount":1}],"recentTriggers":[{"eventId":900,"triggerType":"enter","severity":"critical","occurredAt":"2026-11-01T00:00:00Z","incidentStatus":"active","lifecycleStatus":"open","resourceRef":"fleet/0/10"}]}}"""),
        _ => RawJson("""{"success":true,"data":{"ruleId":44,"items":[{"eventId":900,"triggerType":"enter","severity":"critical","occurredAt":"2026-11-01T00:00:00Z","incidentStatus":"active","lifecycleStatus":"open","resourceRef":"fleet/0/10"}],"nextCursor":"cur-2"}}"""),
    };

    private static HttpResponseMessage RouteWebhookChannelResponse(string path)
    {
        if (path.EndsWith("/channels", StringComparison.Ordinal))
        {
            return RawJson("""{"success":true,"data":[{"channel":"webhook","paused":false},{"channel":"slack","paused":true}]}""");
        }

        if (path.EndsWith("/pause", StringComparison.Ordinal))
        {
            return RawJson("""{"success":true,"data":{"channel":"webhook","paused":true}}""");
        }

        if (path.EndsWith("/resume", StringComparison.Ordinal))
        {
            return RawJson("""{"success":true,"data":{"channel":"webhook","paused":false}}""");
        }

        return RawJson("""{"success":true,"data":{"redriven":7}}""");
    }

    private static HttpResponseMessage RouteScheduleResponse(HttpMethod method, string path, string? body)
    {
        if (method == HttpMethod.Get && path == "/api/v1/console/workflow-publications")
        {
            return RawJson(PublicationsListJson);
        }

        if (path.EndsWith("/runs", StringComparison.Ordinal))
        {
            return RawJson(PublicationRunJson, HttpStatusCode.Created);
        }

        var status = path.EndsWith("/status", StringComparison.Ordinal) && body?.Contains("Disabled", StringComparison.Ordinal) == true
            ? "Disabled"
            : "Active";
        return RawJson("""{"success":true,"data":{"publicationId":"pub-nightly","packageId":"pkg-etl","packageVersion":2,"packageHash":"abc","target":"Schedule","status":"__STATUS__","schedule":{"cronExpression":"0 2 * * *","timeZone":"UTC","enabled":true},"eligibility":{"isValid":true,"failures":[],"warnings":[]},"createdAt":"2026-11-01T00:00:00Z","provenance":{}}}""".Replace("__STATUS__", status, StringComparison.Ordinal));
    }

    private static HttpResponseMessage RawJson(string json, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
