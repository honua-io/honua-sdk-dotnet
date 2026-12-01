// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using System.Text.Json;
using Honua.Sdk.Processes;
using static Honua.Sdk.Processes.Tests.RecordingProcessesTestFixture;

namespace Honua.Sdk.Processes.Tests;

public sealed class HonuaGeoprocessingTop12Tests
{
    private const string SampleFeatureCollection = """
        {"type":"FeatureCollection","features":[{"type":"Feature","properties":{"id":1,"pop":10},"geometry":{"type":"Point","coordinates":[-157.86,21.31]}}]}
        """;

    private const string SampleZonesCollection = """
        {"type":"FeatureCollection","features":[{"type":"Feature","properties":{"zone":"A"},"geometry":{"type":"Polygon","coordinates":[[[-157.9,21.2],[-157.8,21.2],[-157.8,21.4],[-157.9,21.4],[-157.9,21.2]]]}}]}
        """;

    private static readonly string SampleRasterBase64 = Convert.ToBase64String("II*\0fake-geotiff"u8.ToArray());

    [Fact]
    public async Task SpatialJoinAsync_DispatchesCatalogAndManagedProcessesWithExactInputs()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);

        var targetCatalog = HonuaLayerReference.FromCatalogLayer(
            10,
            new HonuaLayerSelection { Where = "active = 1", ObjectIds = [1, 2] });
        var joinCatalog = HonuaLayerReference.FromCatalogLayer(20);
        _ = await client.SpatialJoinAsync(
            targetCatalog,
            new HonuaSpatialJoinRequest
            {
                JoinLayer = joinCatalog,
                JoinWhere = "zone = 'A'",
                Predicate = "dwithin",
                Distance = 500,
                CarryFields = ["zone", "code"],
                OutStatistics = """[{"statisticType":"sum","onStatisticField":"pop","outStatisticFieldName":"sum_pop"}]"""
            });

        var inlineTarget = HonuaLayerReference.FromGeoJson(SampleFeatureCollection, HonuaCrsReference.FromEpsg(3857));
        var inlineJoin = HonuaLayerReference.FromArtifact("honua-feature-stream:job-0/join");
        _ = await client.SpatialJoinAsync(
            inlineTarget,
            new HonuaSpatialJoinRequest
            {
                JoinLayer = inlineJoin,
                Predicate = "within",
                Statistics = ["pop:sum", "pop:mean"]
            });

        Assert.Equal(2, calls.Count);
        Assert.Equal("analytics.spatial-join", calls[0].ProcessId);
        Assert.Equal("10", calls[0].Inputs.GetProperty("layerId").GetString());
        Assert.Equal("20", calls[0].Inputs.GetProperty("joinLayerId").GetString());
        Assert.Equal("active = 1", calls[0].Inputs.GetProperty("where").GetString());
        Assert.Equal("1,2", calls[0].Inputs.GetProperty("objectIds").GetString());
        Assert.Equal("zone = 'A'", calls[0].Inputs.GetProperty("joinWhere").GetString());
        Assert.Equal("dwithin", calls[0].Inputs.GetProperty("predicate").GetString());
        Assert.Equal("500", calls[0].Inputs.GetProperty("distance").GetString());
        Assert.Equal("zone,code", calls[0].Inputs.GetProperty("carryFields").GetString());
        Assert.True(calls[0].Inputs.TryGetProperty("outStatistics", out _));

        Assert.Equal("analytics.spatial-join-managed", calls[1].ProcessId);
        Assert.StartsWith("data:application/geo+json;base64,", calls[1].Inputs.GetProperty("input").GetString(), StringComparison.Ordinal);
        Assert.Equal("honua-feature-stream:job-0/join", calls[1].Inputs.GetProperty("join").GetString());
        Assert.Equal("within", calls[1].Inputs.GetProperty("predicate").GetString());
        Assert.Equal("pop:sum;pop:mean", calls[1].Inputs.GetProperty("statistics").GetString());
        Assert.False(calls[1].Inputs.TryGetProperty("sourceCrs", out _));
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
    public async Task SummarizeNearClusterDensityHotspot_EmitExactCatalogProcessIdsAndParameters()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var inline = HonuaLayerReference.FromGeoJson(SampleFeatureCollection, HonuaCrsReference.FromEpsg(3857));
        var nearRef = HonuaLayerReference.FromArtifact("honua-feature-stream:job-1/ref");

        _ = await client.SummarizeAsync(inline, new HonuaSummarizeOptions
        {
            CaseFields = ["region", "type"],
            Statistics = ["pop:sum", "pop:stddev"]
        });
        _ = await client.NearAsync(inline, new HonuaNearRequest
        {
            NearLayer = nearRef,
            NearIdField = "station_id",
            SearchRadius = 1500.5
        });
        _ = await client.ClusterAsync(inline, new HonuaClusterOptions
        {
            Algorithm = "dbscan",
            Eps = 250,
            MinPoints = 4
        });
        _ = await client.ClusterAsync(inline, new HonuaClusterOptions
        {
            Algorithm = "k-means",
            K = 5
        });
        _ = await client.DensityAsync(inline, new HonuaDensityOptions
        {
            CellSize = 500,
            Mode = "square",
            WeightField = "pop"
        });
        _ = await client.HotspotAsync(inline, new HonuaHotspotOptions
        {
            Field = "pop",
            DistanceBand = 1000
        });

        Assert.Equal(6, calls.Count);

        Assert.Equal("statistics.summarize", calls[0].ProcessId);
        Assert.Equal("region,type", calls[0].Inputs.GetProperty("caseFields").GetString());
        Assert.Equal("pop:sum;pop:stddev", calls[0].Inputs.GetProperty("statistics").GetString());
        Assert.False(calls[0].Inputs.TryGetProperty("sourceCrs", out _));

        Assert.Equal("proximity.near", calls[1].ProcessId);
        Assert.Equal("honua-feature-stream:job-1/ref", calls[1].Inputs.GetProperty("near").GetString());
        Assert.Equal("station_id", calls[1].Inputs.GetProperty("nearIdField").GetString());
        Assert.Equal("1500.5", calls[1].Inputs.GetProperty("searchRadius").GetString());

        Assert.Equal("analytics.cluster-managed", calls[2].ProcessId);
        Assert.Equal("dbscan", calls[2].Inputs.GetProperty("algorithm").GetString());
        Assert.Equal("250", calls[2].Inputs.GetProperty("eps").GetString());
        Assert.Equal("4", calls[2].Inputs.GetProperty("minPoints").GetString());

        Assert.Equal("analytics.cluster-managed", calls[3].ProcessId);
        Assert.Equal("kmeans", calls[3].Inputs.GetProperty("algorithm").GetString());
        Assert.Equal("5", calls[3].Inputs.GetProperty("k").GetString());

        Assert.Equal("analytics.density-managed", calls[4].ProcessId);
        Assert.Equal("square", calls[4].Inputs.GetProperty("mode").GetString());
        Assert.Equal("500", calls[4].Inputs.GetProperty("cellSize").GetString());
        Assert.Equal("pop", calls[4].Inputs.GetProperty("weightField").GetString());

        Assert.Equal("analytics.hotspot-managed", calls[5].ProcessId);
        Assert.Equal("pop", calls[5].Inputs.GetProperty("field").GetString());
        Assert.Equal("1000", calls[5].Inputs.GetProperty("distanceBand").GetString());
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
    public async Task RasterAndSurfaceTools_EmitExactCatalogProcessIdsAndParameters()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var inlineRaster = HonuaRasterReference.FromBase64(SampleRasterBase64);
        var bytesRaster = HonuaRasterReference.FromBytes("II*\0band-b"u8.ToArray());
        var catalogRaster = HonuaRasterReference.FromCatalogLayer(42);
        var registeredRaster = HonuaRasterReference.FromRasterId(9001);
        var zones = HonuaLayerReference.FromGeoJson(SampleZonesCollection);

        _ = await client.ZonalStatisticsAsync(catalogRaster, new HonuaZonalStatisticsRequest
        {
            Zones = zones,
            Band = 2,
            Statistics = ["count", "mean", "max"]
        });
        _ = await client.MapAlgebraAsync(new HonuaMapAlgebraRequest
        {
            Sources = [inlineRaster, bytesRaster],
            Expression = "(A-B)/(A+B)",
            DataType = "Float32",
            NoData = -9999
        });
        _ = await client.SpectralIndexAsync(new HonuaSpectralIndexRequest
        {
            Index = "savi",
            Red = inlineRaster,
            Nir = bytesRaster,
            SoilFactor = 0.5,
            NoData = -9999
        });
        _ = await client.ViewshedAsync(registeredRaster, new HonuaViewshedOptions
        {
            ObserverX = -157.86,
            ObserverY = 21.31,
            ObserverHeight = 15,
            TargetHeight = 2,
            MaxDistance = 5000
        });
        _ = await client.SlopeAsync(inlineRaster, new HonuaSlopeOptions
        {
            Units = "percent",
            ZFactor = 1.5
        });
        _ = await client.ContourAsync(catalogRaster, new HonuaContourOptions
        {
            Interval = 10,
            BaseElevation = 0
        });

        Assert.Equal(6, calls.Count);

        Assert.Equal("raster.zonal-statistics", calls[0].ProcessId);
        Assert.Equal("42", calls[0].Inputs.GetProperty("layerId").GetString());
        var decodedZones = Encoding.UTF8.GetString(Convert.FromBase64String(calls[0].Inputs.GetProperty("zones").GetString()!));
        Assert.Contains("FeatureCollection", decodedZones, StringComparison.Ordinal);
        Assert.Equal("2", calls[0].Inputs.GetProperty("band").GetString());
        Assert.Equal("count,mean,max", calls[0].Inputs.GetProperty("statistics").GetString());

        Assert.Equal("raster.map-algebra", calls[1].ProcessId);
        Assert.Equal($"{SampleRasterBase64}|{bytesRaster.Base64GeoTiff}", calls[1].Inputs.GetProperty("sources").GetString());
        Assert.Equal("(A-B)/(A+B)", calls[1].Inputs.GetProperty("expression").GetString());
        Assert.Equal("Float32", calls[1].Inputs.GetProperty("dataType").GetString());
        Assert.Equal("-9999", calls[1].Inputs.GetProperty("noData").GetString());

        Assert.Equal("raster.spectral-index", calls[2].ProcessId);
        Assert.Equal("SAVI", calls[2].Inputs.GetProperty("index").GetString());
        Assert.Equal(SampleRasterBase64, calls[2].Inputs.GetProperty("red").GetString());
        Assert.Equal(bytesRaster.Base64GeoTiff, calls[2].Inputs.GetProperty("nir").GetString());
        Assert.Equal("0.5", calls[2].Inputs.GetProperty("L").GetString());

        Assert.Equal("surface.viewshed", calls[3].ProcessId);
        Assert.Equal("9001", calls[3].Inputs.GetProperty("rasterId").GetString());
        Assert.Equal(-157.86, double.Parse(calls[3].Inputs.GetProperty("observerX").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(21.31, double.Parse(calls[3].Inputs.GetProperty("observerY").GetString()!, System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("15", calls[3].Inputs.GetProperty("observerHeight").GetString());
        Assert.Equal("2", calls[3].Inputs.GetProperty("targetHeight").GetString());
        Assert.Equal("5000", calls[3].Inputs.GetProperty("maxDistance").GetString());

        Assert.Equal("surface.slope", calls[4].ProcessId);
        Assert.Equal(SampleRasterBase64, calls[4].Inputs.GetProperty("source").GetString());
        Assert.Equal("percent", calls[4].Inputs.GetProperty("units").GetString());
        Assert.Equal("1.5", calls[4].Inputs.GetProperty("zFactor").GetString());

        Assert.Equal("surface.contour", calls[5].ProcessId);
        Assert.Equal("42", calls[5].Inputs.GetProperty("layerId").GetString());
        Assert.Equal("10", calls[5].Inputs.GetProperty("interval").GetString());
        Assert.Equal("0", calls[5].Inputs.GetProperty("base").GetString());
    }

    [Fact]
    public async Task RasterAndSurfaceTools_ValidateInputsFailFast()
    {
        var client = CreateThrowingClient();
        var inlineRaster = HonuaRasterReference.FromBase64(SampleRasterBase64);
        var catalogRaster = HonuaRasterReference.FromCatalogLayer(1);

        Assert.Throws<ArgumentException>(() => HonuaRasterReference.FromBytes(ReadOnlyMemory<byte>.Empty));
        Assert.Throws<ArgumentOutOfRangeException>(() => HonuaRasterReference.FromCatalogLayer(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => HonuaRasterReference.FromRasterId(0));

        await Assert.ThrowsAsync<ArgumentException>(() => client.ZonalStatisticsAsync(
            inlineRaster,
            new HonuaZonalStatisticsRequest { Zones = HonuaLayerReference.FromCatalogLayer(5) }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.MapAlgebraAsync(
            new HonuaMapAlgebraRequest { Sources = [], Expression = "A" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.MapAlgebraAsync(
            new HonuaMapAlgebraRequest { Sources = [catalogRaster], Expression = "A" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SpectralIndexAsync(
            new HonuaSpectralIndexRequest { Index = "NDVI", Red = inlineRaster }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SpectralIndexAsync(
            new HonuaSpectralIndexRequest { Index = "EVI", Red = inlineRaster, Nir = inlineRaster }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.SpectralIndexAsync(
            new HonuaSpectralIndexRequest { Index = "SAVI", Red = inlineRaster, Nir = inlineRaster, SoilFactor = 1.5 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ViewshedAsync(
            inlineRaster,
            new HonuaViewshedOptions { ObserverX = 0, ObserverY = 0, ObserverHeight = -1 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SlopeAsync(
            inlineRaster,
            new HonuaSlopeOptions { Units = "radians" }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ContourAsync(
            inlineRaster,
            new HonuaContourOptions { Interval = 0 }));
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
        Assert.Equal("run-w2-2-near", calls[1].IdempotencyKey);
        Assert.Equal("run-w2-3-cluster", calls[2].IdempotencyKey);
        Assert.Equal("run-w2-4-density", calls[3].IdempotencyKey);
        Assert.Equal("run-w2-5-hotspot", calls[4].IdempotencyKey);
        Assert.Equal("run-w2-6-summarize", calls[5].IdempotencyKey);
        Assert.All(calls, call => Assert.False(call.Inputs.TryGetProperty("sourceCrs", out _)));
    }

    [Fact]
    public async Task SpectralIndexPresetsAndDefaultOverloads_EmitExpectedInputs()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var band = HonuaRasterReference.FromBase64(SampleRasterBase64);
        var inline = HonuaLayerReference.FromGeoJson(SampleFeatureCollection);

        _ = await client.SpectralIndexAsync(new HonuaSpectralIndexRequest { Index = "NDVI", Red = band, Nir = band });
        _ = await client.SpectralIndexAsync(new HonuaSpectralIndexRequest { Index = "NDWI", Green = band, Nir = band });
        _ = await client.SpectralIndexAsync(new HonuaSpectralIndexRequest { Index = "NDBI", Swir = band, Nir = band });
        _ = await client.SpectralIndexAsync(new HonuaSpectralIndexRequest { Index = "EVI", Red = band, Nir = band, Blue = band });
        _ = await client.SlopeAsync(band);
        _ = await client.SummarizeAsync(inline);
        _ = await client.NearAsync(inline, inline);

        Assert.Equal(7, calls.Count);
        Assert.Equal("NDVI", calls[0].Inputs.GetProperty("index").GetString());
        Assert.Equal("NDWI", calls[1].Inputs.GetProperty("index").GetString());
        Assert.Equal("NDBI", calls[2].Inputs.GetProperty("index").GetString());
        Assert.Equal("EVI", calls[3].Inputs.GetProperty("index").GetString());
        Assert.Equal("surface.slope", calls[4].ProcessId);
        Assert.Equal("statistics.summarize", calls[5].ProcessId);
        Assert.Equal("proximity.near", calls[6].ProcessId);

        await Assert.ThrowsAsync<ArgumentException>(() => client.SpectralIndexAsync(
            new HonuaSpectralIndexRequest { Index = "UNKNOWN", Nir = band, Red = band }));
    }
}
