// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Admin.Tests.Fixtures;
using Honua.Sdk.Testing;

namespace Honua.Sdk.Admin.Tests;

public sealed class GeofenceRuleBuilderAndStreamingTests
{
    [Fact]
    public void EnterAndExitBuilders_ProduceValidatedAlertRuleRequests()
    {
        var enter = GeofenceRuleBuilder
            .Enter("fleet", 0, "Harbor Entry")
            .ForZone(12)
            .WithCooldown(TimeSpan.FromSeconds(45))
            .WithSeverity("critical")
            .WithChannels(["webhook", "slack", "webhook"])
            .Build();

        var exit = GeofenceRuleBuilder
            .Exit("fleet", 1, "Depot Exit")
            .ForZone(15)
            .WithChannel("email")
            .Inactive()
            .Build();

        Assert.Equal("enter", enter.TriggerType);
        Assert.Equal("pro", enter.EditionRequired);
        Assert.Equal(12, enter.ZoneId);
        Assert.Equal(45, enter.CooldownSeconds);
        Assert.Equal("critical", enter.Severity);
        Assert.Equal(["webhook", "slack"], enter.Channels);
        Assert.True(enter.IsActive);

        Assert.Equal("exit", exit.TriggerType);
        Assert.Equal(15, exit.ZoneId);
        Assert.Equal(["email"], exit.Channels);
        Assert.False(exit.IsActive);
    }

    [Fact]
    public void DwellBuilder_SerializesPositiveDwellSecondsAndMergesCustomConditions()
    {
        var request = GeofenceRuleBuilder
            .Dwell("fleet", 0, "Idle Yard Dwell")
            .ForZone(9)
            .WithConditionsJson("""{"predicate":"idle_vehicle","dwellSeconds":10}""")
            .WithDwellDuration(TimeSpan.FromMinutes(5))
            .WithChannel("webhook")
            .Build();

        Assert.Equal("dwell", request.TriggerType);
        Assert.Equal("enterprise", request.EditionRequired);
        using var doc = JsonDocument.Parse(request.ConditionsJson);
        Assert.Equal("idle_vehicle", doc.RootElement.GetProperty("predicate").GetString());
        Assert.Equal(300, doc.RootElement.GetProperty("dwellSeconds").GetInt32());
    }

    [Fact]
    public void DwellBuilder_WithoutPositiveDwellSeconds_ThrowsInvalidOperationException()
    {
        var builder = GeofenceRuleBuilder.Dwell("fleet", 0, "Missing Dwell");

        Assert.Throws<InvalidOperationException>(() => builder.Build());
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.WithDwellDuration(TimeSpan.Zero));
    }

    [Fact]
    public async Task StreamAlertRuleEventsAsync_FollowsCursorsUntilNoneIsReturned()
    {
        var requests = new List<string>();
        IHonuaAdminAlertsClient client = TestHelpers.CreateClient(request =>
        {
            requests.Add(request.RequestUri!.PathAndQuery);
            var json = request.RequestUri.Query.Contains("before=cur-1", StringComparison.Ordinal)
                ? """{"success":true,"data":{"ruleId":44,"items":[{"eventId":102,"triggerType":"enter","severity":"warning","occurredAt":"2026-11-01T00:05:00Z","incidentStatus":"active","lifecycleStatus":"open","resourceRef":"fleet/0/2"}],"nextCursor":null}}"""
                : """{"success":true,"data":{"ruleId":44,"items":[{"eventId":101,"triggerType":"enter","severity":"warning","occurredAt":"2026-11-01T00:00:00Z","incidentStatus":"active","lifecycleStatus":"open","resourceRef":"fleet/0/1"}],"nextCursor":"cur-1"}}""";
            return Task.FromResult(CreateJsonResponse(json));
        });

        var items = new List<AlertRuleRecentTriggerResponse>();
        await foreach (var item in client.StreamAlertRuleEventsAsync(new AlertRuleEventStreamRequest { RuleId = 44, PageSize = 1 }))
        {
            items.Add(item);
        }

        Assert.Equal([101, 102], items.Select(static i => i.EventId).ToArray());
        Assert.Equal(
            [
                "/api/v1/admin/alerts/rules/44/events?limit=1",
                "/api/v1/admin/alerts/rules/44/events?limit=1&before=cur-1",
            ],
            requests);
    }

    [Fact]
    public Task StreamAlertRuleEventsAsync_CursorRepeats_Throws()
        => ExpectedFailure.WaitingOnAsync("#806", "No exception was thrown", async () =>
        {
            IHonuaAdminAlertsClient client = TestHelpers.CreateClient(_ => Task.FromResult(CreateJsonResponse(
                """{"success":true,"data":{"ruleId":44,"items":[{"eventId":101,"triggerType":"enter","severity":"warning","occurredAt":"2026-11-01T00:00:00Z","incidentStatus":"active","lifecycleStatus":"open","resourceRef":"fleet/0/1"}],"nextCursor":"cur-1"}}""")));

            await Assert.ThrowsAnyAsync<Exception>(async () =>
                await client.StreamAlertRuleEventsAsync(new AlertRuleEventStreamRequest { RuleId = 44, PageSize = 1 }).Take(10).CountAsync());
        });

    [Fact]
    public async Task StreamObservabilityAlertsAsync_FollowsCursorAcrossPages()
    {
        var calls = 0;
        IHonuaAdminAlertsClient client = TestHelpers.CreateClient(request =>
        {
            calls++;
            var json = calls == 1
                ? """{"items":[{"eventId":501,"ruleId":44,"serviceId":"fleet","layerId":0,"objectId":1,"triggerType":"enter","severity":"warning","occurredAt":"2026-11-01T00:00:00Z","incidentStatus":"active","incidentDurationMs":100,"lifecycleStatus":"open","resourceRef":"fleet/0/1"}],"nextCursor":"page-2"}"""
                : """{"items":[{"eventId":502,"ruleId":44,"serviceId":"fleet","layerId":0,"objectId":2,"triggerType":"exit","severity":"warning","occurredAt":"2026-11-01T00:01:00Z","incidentStatus":"resolved","incidentDurationMs":200,"lifecycleStatus":"resolved","resourceRef":"fleet/0/2"}],"nextCursor":null}""";
            return Task.FromResult(CreateJsonResponse(json));
        });

        var items = new List<ObservabilityAlertEventResponse>();
        await foreach (var item in client.StreamObservabilityAlertsAsync(new ObservabilityAlertsQuery { ServiceId = "fleet", PageSize = 1 }))
        {
            items.Add(item);
        }

        Assert.Equal([501, 502], items.Select(static i => i.EventId).ToArray());
        Assert.Equal(2, calls);
    }

    private static HttpResponseMessage CreateJsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };
}
