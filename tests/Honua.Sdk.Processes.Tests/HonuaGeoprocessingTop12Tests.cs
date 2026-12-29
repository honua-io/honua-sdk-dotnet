// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Processes;
using static Honua.Sdk.Processes.Tests.RecordingProcessesTestFixture;

namespace Honua.Sdk.Processes.Tests;

public sealed class HonuaGeoprocessingTop12Tests
{
    private const string SampleFeatureCollection = """
        {"type":"FeatureCollection","features":[{"type":"Feature","properties":{"id":1,"pop":10},"geometry":{"type":"Point","coordinates":[-157.86,21.31]}}]}
        """;

    [Fact]
    public async Task SpatialJoinAsync_DispatchesCatalogProcessWithExactInputs()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);

        var target = HonuaLayerReference.FromCatalogLayer(
            10,
            new HonuaLayerSelection { Where = "active = 1", ObjectIds = [1, 2] });
        _ = await client.SpatialJoinAsync(
            target,
            new HonuaSpatialJoinRequest
            {
                JoinLayer = HonuaLayerReference.FromCatalogLayer(20),
                JoinWhere = "zone = 'A'",
                Predicate = "dwithin",
                Distance = 500,
                CarryFields = ["zone", "code"],
                OutStatistics = """[{"statisticType":"sum","onStatisticField":"pop","outStatisticFieldName":"sum_pop"}]"""
            });

        var call = Assert.Single(calls);
        Assert.Equal("analytics.spatial-join", call.ProcessId);
        Assert.Equal("10", call.Inputs.GetProperty("layerId").GetString());
        Assert.Equal("20", call.Inputs.GetProperty("joinLayerId").GetString());
        Assert.Equal("active = 1", call.Inputs.GetProperty("where").GetString());
        Assert.Equal("1,2", call.Inputs.GetProperty("objectIds").GetString());
        Assert.Equal("zone = 'A'", call.Inputs.GetProperty("joinWhere").GetString());
        Assert.Equal("dwithin", call.Inputs.GetProperty("predicate").GetString());
        Assert.Equal("500", call.Inputs.GetProperty("distance").GetString());
        Assert.Equal("zone,code", call.Inputs.GetProperty("carryFields").GetString());
        Assert.True(call.Inputs.TryGetProperty("outStatistics", out _));
    }

    [Fact]
    public async Task SpatialJoinAsync_EmptyTargetObjectIdList_SelectsNoRows()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var target = HonuaLayerReference.FromCatalogLayer(10, new HonuaLayerSelection { Where = "active = 1", ObjectIds = [] });

        _ = await client.SpatialJoinAsync(target, new HonuaSpatialJoinRequest { JoinLayer = HonuaLayerReference.FromCatalogLayer(20) });

        Assert.Equal("1=0", Assert.Single(calls).Inputs.GetProperty("where").GetString());
    }

    [Fact]
    public async Task SpatialJoinAsync_EmptyJoinObjectIdList_IsRefused()
    {
        var client = CreateRecordingClient([]);
        var joinLayer = HonuaLayerReference.FromCatalogLayer(20, new HonuaLayerSelection { ObjectIds = [] });

        await Assert.ThrowsAsync<ArgumentException>(() => client.SpatialJoinAsync(
            HonuaLayerReference.FromCatalogLayer(10), new HonuaSpatialJoinRequest { JoinLayer = joinLayer }));
    }

    [Fact]
    public async Task SpatialJoinAsync_DispatchesManagedProcessWithoutSourceCrs()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var inlineTarget = HonuaLayerReference.FromGeoJson(SampleFeatureCollection, HonuaCrsReference.FromEpsg(3857));
        var inlineJoin = HonuaLayerReference.FromArtifact("honua-feature-stream:v2;job-0/join");

        _ = await client.SpatialJoinAsync(
            inlineTarget,
            new HonuaSpatialJoinRequest
            {
                JoinLayer = inlineJoin,
                Predicate = "within",
                Statistics = ["pop:sum", "pop:mean"]
            });

        var call = Assert.Single(calls);
        Assert.Equal("analytics.spatial-join-managed", call.ProcessId);
        Assert.StartsWith("data:application/geo+json;base64,", call.Inputs.GetProperty("input").GetString(), StringComparison.Ordinal);
        Assert.Equal("honua-feature-stream:v2;job-0/join", call.Inputs.GetProperty("join").GetString());
        Assert.Equal("within", call.Inputs.GetProperty("predicate").GetString());
        Assert.Equal("pop:sum;pop:mean", call.Inputs.GetProperty("statistics").GetString());
        Assert.False(call.Inputs.TryGetProperty("sourceCrs", out _));
    }

    [Fact]
    public async Task SpatialJoinAsync_ValidatesKindMismatchesAndPathSpecificOptions()
    {
        var client = CreateThrowingClient();
        var catalog = HonuaLayerReference.FromCatalogLayer(1);
        var inline = HonuaLayerReference.FromGeoJson(SampleFeatureCollection);

        await Assert.ThrowsAsync<ArgumentException>(() => client.SpatialJoinAsync(catalog, inline));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SpatialJoinAsync(
            catalog,
            new HonuaSpatialJoinRequest { JoinLayer = catalog, Statistics = ["pop:sum"] }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SpatialJoinAsync(
            inline,
            new HonuaSpatialJoinRequest { JoinLayer = inline, Predicate = "dwithin" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SpatialJoinAsync(
            inline,
            new HonuaSpatialJoinRequest { JoinLayer = inline, Distance = 10 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SpatialJoinAsync(
            HonuaLayerReference.FromCatalogLayer(1, outputCrs: HonuaCrsReference.FromEpsg(3857)),
            catalog));
    }

    [Fact]
    public async Task SummarizeAndNear_EmitExactCatalogProcessIdsAndParameters()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var inline = HonuaLayerReference.FromGeoJson(SampleFeatureCollection, HonuaCrsReference.FromEpsg(3857));
        var nearRef = HonuaLayerReference.FromArtifact("honua-feature-stream:v2;job-1/ref");

        _ = await client.SummarizeAsync(inline, new HonuaSummarizeOptions
        {
            CaseFields = ["region", "type"],
            Statistics = ["pop:sum", "pop:stddev"]
        });
        _ = await client.SummarizeAsync(inline);
        _ = await client.NearAsync(inline, new HonuaNearRequest
        {
            NearLayer = nearRef,
            NearIdField = "station_id",
            SearchRadius = 1500.5
        });
        _ = await client.NearAsync(inline, inline);

        Assert.Equal(4, calls.Count);
        Assert.Equal("statistics.summarize", calls[0].ProcessId);
        Assert.Equal("region,type", calls[0].Inputs.GetProperty("caseFields").GetString());
        Assert.Equal("pop:sum;pop:stddev", calls[0].Inputs.GetProperty("statistics").GetString());
        Assert.False(calls[0].Inputs.TryGetProperty("sourceCrs", out _));
        Assert.Equal("statistics.summarize", calls[1].ProcessId);

        Assert.Equal("proximity.near", calls[2].ProcessId);
        Assert.Equal("honua-feature-stream:v2;job-1/ref", calls[2].Inputs.GetProperty("near").GetString());
        Assert.Equal("station_id", calls[2].Inputs.GetProperty("nearIdField").GetString());
        Assert.Equal("1500.5", calls[2].Inputs.GetProperty("searchRadius").GetString());
        Assert.Equal("proximity.near", calls[3].ProcessId);
    }

    [Fact]
    public async Task ClusterDensityAndHotspot_EmitExactCatalogProcessIdsAndParameters()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var inline = HonuaLayerReference.FromGeoJson(SampleFeatureCollection, HonuaCrsReference.FromEpsg(3857));

        _ = await client.ClusterAsync(inline, new HonuaClusterOptions { Algorithm = "dbscan", Eps = 250, MinPoints = 4 });
        _ = await client.ClusterAsync(inline, new HonuaClusterOptions { Algorithm = "k-means", K = 5 });
        _ = await client.DensityAsync(inline, new HonuaDensityOptions { CellSize = 500, Mode = "square", WeightField = "pop" });
        _ = await client.HotspotAsync(inline, new HonuaHotspotOptions { Field = "pop", DistanceBand = 1000 });

        Assert.Equal(4, calls.Count);
        Assert.Equal("analytics.cluster-managed", calls[0].ProcessId);
        Assert.Equal("dbscan", calls[0].Inputs.GetProperty("algorithm").GetString());
        Assert.Equal("250", calls[0].Inputs.GetProperty("eps").GetString());
        Assert.Equal("4", calls[0].Inputs.GetProperty("minPoints").GetString());

        Assert.Equal("analytics.cluster-managed", calls[1].ProcessId);
        Assert.Equal("kmeans", calls[1].Inputs.GetProperty("algorithm").GetString());
        Assert.Equal("5", calls[1].Inputs.GetProperty("k").GetString());

        Assert.Equal("analytics.density-managed", calls[2].ProcessId);
        Assert.Equal("square", calls[2].Inputs.GetProperty("mode").GetString());
        Assert.Equal("500", calls[2].Inputs.GetProperty("cellSize").GetString());
        Assert.Equal("pop", calls[2].Inputs.GetProperty("weightField").GetString());

        Assert.Equal("analytics.hotspot-managed", calls[3].ProcessId);
        Assert.Equal("pop", calls[3].Inputs.GetProperty("field").GetString());
        Assert.Equal("1000", calls[3].Inputs.GetProperty("distanceBand").GetString());
    }

    [Fact]
    public async Task ManagedVectorAnalytics_ValidateInputsFailFast()
    {
        var client = CreateThrowingClient();
        var catalog = HonuaLayerReference.FromCatalogLayer(3);
        var inline = HonuaLayerReference.FromGeoJson(SampleFeatureCollection);

        await Assert.ThrowsAsync<ArgumentException>(() => client.SummarizeAsync(catalog));
        await Assert.ThrowsAsync<ArgumentException>(() => client.NearAsync(catalog, inline));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ClusterAsync(catalog, new HonuaClusterOptions { Eps = 10, MinPoints = 2 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ClusterAsync(inline, new HonuaClusterOptions { Algorithm = "dbscan", MinPoints = 2 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ClusterAsync(inline, new HonuaClusterOptions { Algorithm = "kmeans" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ClusterAsync(inline, new HonuaClusterOptions { Algorithm = "hierarchical" }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.DensityAsync(inline, new HonuaDensityOptions { CellSize = 0 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.DensityAsync(catalog, new HonuaDensityOptions { CellSize = 100 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.HotspotAsync(inline, new HonuaHotspotOptions { Field = " ", DistanceBand = 100 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.HotspotAsync(inline, new HonuaHotspotOptions { Field = "pop", DistanceBand = -5 }));
    }

    [Fact]
    public async Task Chain_ExecutesAnalyticsStepsWithDerivedIdempotencyKeys()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var inline = HonuaLayerReference.FromGeoJson(SampleFeatureCollection, HonuaCrsReference.FromEpsg(3857));
        var other = HonuaLayerReference.FromGeoJson(SampleFeatureCollection);

        var result = await client
            .Chain(inline, new HonuaGeoprocessingChainOptions { IdempotencyPrefix = "run-w2" })
            .SpatialJoin(other)
            .Near(other)
            .Cluster(new HonuaClusterOptions { Algorithm = "dbscan", Eps = 100, MinPoints = 2 })
            .Density(new HonuaDensityOptions { CellSize = 250 })
            .Hotspot(new HonuaHotspotOptions { Field = "pop", DistanceBand = 500 })
            .Summarize(new HonuaSummarizeOptions { CaseFields = ["zone"] })
            .RunAsync();

        Assert.Equal(
            [
                "analytics.spatial-join-managed",
                "proximity.near",
                "analytics.cluster-managed",
                "analytics.density-managed",
                "analytics.hotspot-managed",
                "statistics.summarize"
            ],
            result.Steps.Select(step => step.ProcessId));

        Assert.Equal("run-w2-1-spatial-join", calls[0].IdempotencyKey);
        Assert.Equal("run-w2-6-summarize", calls[5].IdempotencyKey);
        Assert.All(calls, call => Assert.False(call.Inputs.TryGetProperty("sourceCrs", out _)));
    }
}
