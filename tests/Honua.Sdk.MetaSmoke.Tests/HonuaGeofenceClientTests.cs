// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Models;
using Honua.Sdk.Geofencing;
using Honua.Sdk.Geometry;
using NetTopologySuite;
using NetTopologySuite.Geometries;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests;

public sealed class HonuaGeofenceClientTests
{
    private static readonly GeometryFactory Wgs84Factory =
        NtsGeometryServices.Instance.CreateGeometryFactory(srid: 4326);

    [Fact]
    public async Task CreateZoneAsync_FromNtsPolygonAndGeoJson_SerializesCleanWktToAdminClient()
    {
        var captured = new List<AlertZoneRequest>();
        var stub = new StubAlertsClient { OnCreateZone = captured.Add };
        var facade = new HonuaGeofenceClient(stub);

        var polygon = Wgs84Factory.CreatePolygon(
        [
            new Coordinate(-157.86, 21.30),
            new Coordinate(-157.85, 21.30),
            new Coordinate(-157.85, 21.31),
            new Coordinate(-157.86, 21.31),
            new Coordinate(-157.86, 21.30),
        ]);
        var geoJson = """{"type":"MultiPolygon","coordinates":[[[[-157.86,21.30],[-157.85,21.30],[-157.85,21.31],[-157.86,21.31],[-157.86,21.30]]]]}""";

        await facade.CreateZoneAsync(HonuaGeofenceZoneRequest.FromGeometry("fleet", "Harbor", polygon));
        await facade.CreateZoneAsync(HonuaGeofenceZoneRequest.FromGeoJson("fleet", "HarborMulti", geoJson));

        Assert.Equal(2, captured.Count);
        Assert.StartsWith("POLYGON", captured[0].Wkt, StringComparison.Ordinal);
        Assert.Equal(4326, captured[0].Srid);
        Assert.StartsWith("MULTIPOLYGON", captured[1].Wkt, StringComparison.Ordinal);
        Assert.Equal(4326, captured[1].Srid);
    }

    [Fact]
    public void ZoneRequest_RejectsNonPolygonalOrAmbiguousGeometries()
    {
        var point = Wgs84Factory.CreatePoint(new Coordinate(-157.85, 21.30));

        Assert.Throws<ArgumentException>(() =>
            HonuaGeofenceZoneRequest.FromGeometry("fleet", "Bad", point).ToAlertZoneRequest());
        Assert.Throws<ArgumentException>(() =>
            new HonuaGeofenceZoneRequest { ServiceId = "fleet", ZoneName = "Empty" }.ToAlertZoneRequest());
    }

    [Fact]
    public async Task SyncMonitorZonesAsync_LoadsActiveServerZonesIntoLocalMonitorAndEvaluates()
    {
        var stub = new StubAlertsClient
        {
            Zones =
            [
                new AlertZoneResponse
                {
                    ZoneId = 42,
                    ServiceId = "fleet",
                    ZoneName = "Harbor",
                    Wkt = "POLYGON((-157.86 21.30, -157.85 21.30, -157.85 21.31, -157.86 21.31, -157.86 21.30))",
                    Srid = 4326,
                    Metadata = new Dictionary<string, string?> { ["tier"] = "primary" },
                    IsActive = true,
                },
                new AlertZoneResponse
                {
                    ZoneId = 99,
                    ServiceId = "fleet",
                    ZoneName = "InactiveZone",
                    Wkt = "POLYGON((0 0, 1 0, 1 1, 0 0))",
                    Srid = 4326,
                    IsActive = false,
                },
            ],
        };
        var facade = new HonuaGeofenceClient(stub);
        using var monitor = new GeofenceMonitor();

        var synced = await facade.SyncMonitorZonesAsync(monitor, "fleet");
        var events = monitor.ProcessPosition(new HonuaGeofencePosition
        {
            Location = Wgs84Factory.CreatePoint(new Coordinate(-157.855, 21.305)),
            TrackId = "vessel-7",
        });

        Assert.Single(synced);
        Assert.Equal(["42"], monitor.ZoneIds);
        var enter = Assert.Single(events);
        Assert.Equal("42", enter.ZoneId);
        Assert.Equal(GeofenceEventKind.Enter, enter.Kind);
        Assert.Equal("Harbor", enter.Metadata["zoneName"]);
        Assert.Equal("primary", enter.Metadata["tier"]);
    }

    [Fact]
    public async Task CreateRuleAsync_AndHonuaClientGeofencingFacade_WireThroughAdminAlerts()
    {
        AlertRuleRequest? capturedRule = null;
        var stub = new StubAlertsClient { OnCreateRule = rule => capturedRule = rule };
        var facade = new HonuaGeofenceClient(stub);

        var created = await facade.CreateRuleAsync(
            GeofenceRuleBuilder.Dwell("fleet", 0, "LongStop").ForZone(42).WithDwellDuration(TimeSpan.FromMinutes(3)));

        Assert.Equal(7, created.RuleId);
        Assert.NotNull(capturedRule);
        Assert.Equal("dwell", capturedRule!.TriggerType);
        using var doc = JsonDocument.Parse(capturedRule.ConditionsJson);
        Assert.Equal(180, doc.RootElement.GetProperty("dwellSeconds").GetInt32());

        using var client = HonuaClient.Create("https://honua.example", o => o.ApiKey = "test-key");
        Assert.NotNull(client.Geofencing);
    }

    [Fact]
    public void ToGeofenceZone_NullMetadataFromServerJson_StillBuildsZoneMetadata()
    {
        var response = new AlertZoneResponse
        {
            ZoneId = 55,
            ServiceId = "fleet",
            ZoneName = "NorthGate",
            Wkt = "POLYGON((-157.86 21.30, -157.85 21.30, -157.85 21.31, -157.86 21.31, -157.86 21.30))",
            Srid = 4326,
            Metadata = null!,
            IsActive = true,
        };

        var zone = HonuaGeofenceClient.ToGeofenceZone(response);

        Assert.Equal("55", zone.ZoneId);
        Assert.Equal("NorthGate", zone.Metadata["zoneName"]);
        Assert.Equal("fleet", zone.Metadata["serviceId"]);
    }

    private sealed class StubAlertsClient : IHonuaAdminAlertsClient
    {
        public IReadOnlyList<AlertZoneResponse> Zones { get; init; } = [];
        public Action<AlertZoneRequest>? OnCreateZone { get; init; }
        public Action<AlertRuleRequest>? OnCreateRule { get; init; }

        public Task<IReadOnlyList<AlertZoneResponse>> ListAlertZonesAsync(string? serviceId = null, CancellationToken cancellationToken = default)
            => Task.FromResult(Zones);

        public Task<AlertZoneResponse> CreateAlertZoneAsync(AlertZoneRequest request, CancellationToken cancellationToken = default)
        {
            OnCreateZone?.Invoke(request);
            return Task.FromResult(new AlertZoneResponse
            {
                ZoneId = 42,
                ServiceId = request.ServiceId,
                ZoneName = request.ZoneName,
                Wkt = request.Wkt,
                Srid = request.Srid,
                IsActive = request.IsActive,
            });
        }

        public Task<AlertZoneResponse> UpdateAlertZoneAsync(long zoneId, AlertZoneRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new AlertZoneResponse { ZoneId = zoneId, ServiceId = request.ServiceId, ZoneName = request.ZoneName, Wkt = request.Wkt, Srid = request.Srid, IsActive = request.IsActive });

        public Task DeleteAlertZoneAsync(long zoneId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<IReadOnlyList<AlertRuleResponse>> ListAlertRulesAsync(string? serviceId = null, int? layerId = null, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<AlertRuleResponse>>([]);

        public Task<AlertRuleResponse> CreateAlertRuleAsync(AlertRuleRequest request, CancellationToken cancellationToken = default)
        {
            OnCreateRule?.Invoke(request);
            return Task.FromResult(new AlertRuleResponse { RuleId = 7, ServiceId = request.ServiceId, LayerId = request.LayerId, ZoneId = request.ZoneId, RuleName = request.RuleName, TriggerType = request.TriggerType, ConditionsJson = request.ConditionsJson });
        }

        public Task<AlertRuleResponse> UpdateAlertRuleAsync(long ruleId, AlertRuleRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new AlertRuleResponse { RuleId = ruleId, ServiceId = request.ServiceId, LayerId = request.LayerId, ZoneId = request.ZoneId, RuleName = request.RuleName, TriggerType = request.TriggerType, ConditionsJson = request.ConditionsJson });

        public Task DeleteAlertRuleAsync(long ruleId, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
