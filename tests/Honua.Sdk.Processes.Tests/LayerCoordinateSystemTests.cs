// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Processes.Exceptions;
using static Honua.Sdk.Processes.Tests.RecordingProcessesTestFixture;

namespace Honua.Sdk.Processes.Tests;

public sealed class LayerCoordinateSystemTests
{
    private const string Metres = """
        {"type":"FeatureCollection","features":[{"type":"Feature","properties":{"pop":1},"geometry":{"type":"Point","coordinates":[-17572894.62,2429020.13]}}]}
        """;

    private static readonly HonuaCrsReference WebMercator = HonuaCrsReference.FromEpsg(3857);

    public static TheoryData<string, string> SecondLayers() => new()
    {
        { "clip", "clip" },
        { "intersect", "overlay" },
        { "union", "overlay" },
        { "erase", "erase" },
        { "near", "near" },
        { "join", "join" },
    };

    [Theory]
    [MemberData(nameof(SecondLayers))]
    public async Task DeclaredCrsOfEveryLayer_ReachesTheServer(string operation, string secondInput)
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var layer = HonuaLayerReference.FromGeoJson(Metres, WebMercator);

        await RunAsync(client, operation, layer);
        await ChainOf(client.Chain(layer), operation, layer).RunAsync();

        Assert.Equal(2, calls.Count);
        Assert.All(calls, call =>
        {
            Assert.Equal(3857, SridOf(call.Inputs.GetProperty("input")));
            Assert.Equal(3857, SridOf(call.Inputs.GetProperty(secondInput)));
        });
    }

    [Theory]
    [InlineData("clip")]
    [InlineData("intersect")]
    [InlineData("union")]
    [InlineData("erase")]
    [InlineData("near")]
    [InlineData("spatial-join")]
    public async Task OutputCrsOfASecondLayer_IsRefused(string operation)
    {
        var client = CreateThrowingClient();
        var layer = HonuaLayerReference.FromGeoJson(Metres, WebMercator);
        var second = layer with { OutputCrs = HonuaCrsReference.FromEpsg(2227) };

        var error = await Assert.ThrowsAsync<NotSupportedException>(() => RunAsync(client, operation, layer, second));

        Assert.Contains("2227", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DeclaredCrs_ReachesEverySingleLayerProcess()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var layer = HonuaLayerReference.FromGeoJson(Metres, WebMercator);

        await client.SummarizeAsync(layer);
        await client.ClusterAsync(layer, new HonuaClusterOptions { Eps = 5, MinPoints = 1 });
        await client.DensityAsync(layer, new HonuaDensityOptions { CellSize = 5 });
        await client.HotspotAsync(layer, new HonuaHotspotOptions { Field = "pop", DistanceBand = 5 });

        Assert.Equal(4, calls.Count);
        Assert.All(calls, call => Assert.Equal(3857, SridOf(call.Inputs.GetProperty("input"))));
    }

    [Fact]
    public async Task DeclaredCrsOfZones_ReachesTheServer()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();

        await CreateRecordingClient(calls).ZonalStatisticsAsync(
            HonuaRasterReference.FromCatalogLayer(1),
            new HonuaZonalStatisticsRequest { Zones = HonuaLayerReference.FromGeoJson(Metres, WebMercator) });

        var zones = JsonElement.Parse(Convert.FromBase64String(Assert.Single(calls).Inputs.GetProperty("zones").GetString()!));
        Assert.Equal(3857, ServerInputRules.SridOf(zones));
    }

    [Fact]
    public async Task ResultStatesItsOwnCrs_WhichTheNextStepKeeps()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var layer = HonuaLayerReference.FromGeoJson(Metres, WebMercator);

        await CreateRecordingClient(calls).Chain(layer).Buffer(10).Clip(layer).Summarize().RunAsync();

        Assert.Equal("EPSG:3857", calls[0].Inputs.GetProperty("sourceCrs").GetString());
        Assert.All(calls.Skip(1), call => Assert.Equal(3857, SridOf(call.Inputs.GetProperty("input"))));
    }

    [Fact]
    public async Task LayersTheServerCannotAlign_FailInsteadOfReturningAWrongAnswer()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var feet = HonuaLayerReference.FromGeoJson(Metres, HonuaCrsReference.FromEpsg(2227));
        var degrees = HonuaLayerReference.FromGeoJson(Metres);

        var error = await Assert.ThrowsAsync<HonuaProcessesException>(() => CreateRecordingClient(calls).ClipAsync(degrees, feet));

        Assert.Contains("2227", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CrsThatContradictsTheFeatures_IsRefused()
    {
        var client = CreateThrowingClient();
        var labelled = HonuaLayerReference.FromGeoJson("""
            {"type":"FeatureCollection","features":[],"honua:spatialReference":{"schemaVersion":"honua.feature-crs/v1","state":"known","srid":2227}}
            """, WebMercator);
        var named = HonuaLayerReference.FromGeoJson("""
            {"type":"FeatureCollection","features":[],"crs":{"type":"name","properties":{"name":"urn:ogc:def:crs:EPSG::2227"}}}
            """, WebMercator);

        foreach (var layer in new[] { labelled, named })
        {
            var error = await Assert.ThrowsAsync<ArgumentException>(() => client.ClipAsync(layer, layer));
            Assert.Contains("2227", error.Message, StringComparison.Ordinal);
            await Assert.ThrowsAsync<ArgumentException>(() => client.BufferAsync(layer, 5));
        }
    }

    [Fact]
    public async Task CrsMemberOfTheFeatures_ReachesTheServer()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var named = HonuaLayerReference.FromGeoJson("""
            {"type":"FeatureCollection","features":[],"crs":{"type":"name","properties":{"name":"urn:ogc:def:crs:EPSG::2227"}}}
            """);

        await CreateRecordingClient(calls).ClipAsync(named, named);

        Assert.Equal(2227, SridOf(Assert.Single(calls).Inputs.GetProperty("clip")));
    }

    [Fact]
    public async Task LabellingFeatures_KeepsEveryOtherMemberAndDigit()
    {
        const string collection = """{"type":"FeatureCollection","name":"å","features":[{"type":"Feature","properties":{"id":9223372036854775807,"n":0.10},"geometry":null}]}""";
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();

        await CreateRecordingClient(calls).SummarizeAsync(HonuaLayerReference.FromGeoJson(collection, WebMercator));

        var sent = ServerInputRules.ReadLayer(Assert.Single(calls).Inputs.GetProperty("input"))!.Value;
        Assert.Equal("å", sent.GetProperty("name").GetString());
        var properties = sent.GetProperty("features")[0].GetProperty("properties");
        Assert.Equal("9223372036854775807", properties.GetProperty("id").GetRawText());
        Assert.Equal("0.10", properties.GetProperty("n").GetRawText());
    }

    [Fact]
    public async Task CrsOfAReferencedLayer_IsSentWhereDeclaredAndRefusedElsewhere()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var referenced = HonuaLayerReference.FromArtifact("https://honua.test/parks.geojson", crs: WebMercator);

        await client.BufferAsync(referenced, 5);
        await Assert.ThrowsAsync<NotSupportedException>(() => client.ClipAsync(referenced, referenced));

        Assert.Equal("EPSG:3857", Assert.Single(calls).Inputs.GetProperty("sourceCrs").GetString());
    }

    [Fact]
    public async Task CrsWithoutANumericCode_IsRefused()
    {
        var client = CreateThrowingClient();
        var mars = HonuaLayerReference.FromGeoJson(Metres, HonuaCrsReference.FromCode("IAU:49900"));

        await Assert.ThrowsAsync<ArgumentException>(() => client.SummarizeAsync(mars));
        await Assert.ThrowsAsync<ArgumentException>(() => client.BufferAsync(mars, 5));
        await Assert.ThrowsAsync<ArgumentException>(() => client.DissolveAsync(mars));
    }

    [Theory]
    [InlineData("ESRI:102003", "102003")]
    [InlineData("ESRI:54030", "54030")]
    [InlineData("OGC:CRS84", "EPSG:4326")]
    [InlineData("EPSG:2227", "EPSG:2227")]
    public async Task CrsOfAnyAuthority_IsSentInAFormTheServerReads(string code, string sent)
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var layer = HonuaLayerReference.FromGeoJson(Metres, HonuaCrsReference.FromCode(code));

        await client.BufferAsync(layer, 5);
        await client.DissolveAsync(layer);
        await client.SummarizeAsync(layer);

        Assert.All(calls.Take(2), call => Assert.Equal(sent, call.Inputs.GetProperty("sourceCrs").GetString()));
        Assert.Equal(sent.Split(':')[^1], SridOf(calls[2].Inputs.GetProperty("input")).ToString(CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("""{"wkid":2227}""")]
    [InlineData("""{"state":3,"srid":2227}""")]
    public async Task EveryLabelTheServerReads_IsCompared(string label)
    {
        var layer = HonuaLayerReference.FromGeoJson(
            $$"""{"type":"FeatureCollection","features":[],"honua:spatialReference":{{label}}}""", WebMercator);

        var error = await Assert.ThrowsAsync<ArgumentException>(() => CreateThrowingClient().SummarizeAsync(layer));

        Assert.Contains("2227", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LabelWithAnUnreadableState_IsReplaced()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var layer = HonuaLayerReference.FromGeoJson(
            """{"type":"FeatureCollection","features":[],"honua:spatialReference":{"state":3}}""", WebMercator);

        await CreateRecordingClient(calls).SummarizeAsync(layer);

        Assert.Equal(3857, SridOf(Assert.Single(calls).Inputs.GetProperty("input")));
    }

    [Fact]
    public async Task CrsOfAnInlineArtifact_ReachesTheServer()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var artifact = HonuaLayerReference.FromArtifact(
            "data:application/geo+json;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(Metres)), crs: WebMercator);

        await CreateRecordingClient(calls).ClipAsync(artifact, artifact);

        Assert.Equal(3857, SridOf(Assert.Single(calls).Inputs.GetProperty("clip")));
    }

    private static Task RunAsync(HonuaProcessesClient client, string operation, HonuaLayerReference layer) =>
        RunAsync(client, operation, layer, layer);

    private static Task RunAsync(HonuaProcessesClient client, string operation, HonuaLayerReference layer, HonuaLayerReference second) => operation switch
    {
        "clip" => client.ClipAsync(layer, second),
        "intersect" => client.IntersectAsync(layer, second),
        "union" => client.UnionAsync(layer, second),
        "erase" => client.EraseAsync(layer, second),
        "near" => client.NearAsync(layer, second),
        _ => client.SpatialJoinAsync(layer, second)
    };

    private static HonuaGeoprocessingChain ChainOf(HonuaGeoprocessingChain chain, string operation, HonuaLayerReference layer) => operation switch
    {
        "clip" => chain.Clip(layer),
        "intersect" => chain.Intersect(layer),
        "union" => chain.Union(layer),
        "erase" => chain.Erase(layer),
        "near" => chain.Near(layer),
        _ => chain.SpatialJoin(layer)
    };
}
