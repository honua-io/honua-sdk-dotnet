// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using static Honua.Sdk.Processes.Tests.RecordingProcessesTestFixture;

namespace Honua.Sdk.Processes.Tests;

public sealed class HonuaGeoprocessingExtendedAnalysisTests
{
    private const string SampleGeoJson = """{"type":"FeatureCollection","features":[]}""";
    private static readonly string SampleRasterBase64 = Convert.ToBase64String("II*\0fake-geotiff"u8.ToArray());
    private static readonly string SampleWkbBase64 = Convert.ToBase64String(new byte[] { 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 });

    [Fact]
    public async Task ExtendedVectorTools_EmitExactCatalogProcessIdsAndParameters()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var layerA = HonuaLayerReference.FromGeoJson(SampleGeoJson);
        var layerB = HonuaLayerReference.FromGeoJson(SampleGeoJson);

        _ = await client.MergeAsync(layerA, layerB);
        _ = await client.SplitAsync(layerA, new HonuaSplitOptions { SplitLayer = layerB, SplitField = "zone" });
        _ = await client.SplitAsync(layerA, new HonuaSplitOptions { SplitField = "region" });
        _ = await client.NearTableAsync(layerA, new HonuaNearTableRequest
        {
            NearLayer = layerB,
            InputIdField = "id_a",
            NearIdField = "id_b",
            SearchRadius = 50.5,
        });
        _ = await client.CalculateStatisticsAsync(layerA, new HonuaCalculateStatisticsOptions { Fields = ["pop", "area"] });
        _ = await client.FrequencyAsync(layerA, new HonuaFrequencyOptions
        {
            FrequencyFields = ["class", "zone"],
            SummaryFields = ["area"],
        });

        Assert.Equal(6, calls.Count);
        Assert.Equal("overlay.merge", calls[0].ProcessId);
        Assert.True(calls[0].Inputs.TryGetProperty("input", out _));
        Assert.True(calls[0].Inputs.TryGetProperty("merge", out _));
        Assert.Equal("overlay.split", calls[1].ProcessId);
        Assert.True(calls[1].Inputs.TryGetProperty("split", out _));
        Assert.Equal("zone", calls[1].Inputs.GetProperty("splitField").GetString());
        Assert.Equal("overlay.split", calls[2].ProcessId);
        Assert.False(calls[2].Inputs.TryGetProperty("split", out _));
        Assert.Equal("region", calls[2].Inputs.GetProperty("splitField").GetString());
        Assert.Equal("proximity.near-table", calls[3].ProcessId);
        Assert.Equal("id_a", calls[3].Inputs.GetProperty("inputIdField").GetString());
        Assert.Equal("id_b", calls[3].Inputs.GetProperty("nearIdField").GetString());
        Assert.Equal("50.5", calls[3].Inputs.GetProperty("searchRadius").GetString());
        Assert.Equal("statistics.calculate", calls[4].ProcessId);
        Assert.Equal("pop,area", calls[4].Inputs.GetProperty("fields").GetString());
        Assert.Equal("statistics.frequency", calls[5].ProcessId);
        Assert.Equal("class,zone", calls[5].Inputs.GetProperty("frequencyFields").GetString());
        Assert.Equal("area", calls[5].Inputs.GetProperty("summaryFields").GetString());
    }

    [Fact]
    public async Task ExtendedSurfaceAndRasterTools_EmitExactCatalogProcessIdsAndParameters()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var raster = HonuaRasterReference.FromBase64(SampleRasterBase64);

        _ = await client.RoughnessAsync(raster, new HonuaWindowedSurfaceOptions { WindowRadius = 1 });
        _ = await client.TopographicPositionIndexAsync(raster);
        _ = await client.TerrainRuggednessIndexAsync(raster);
        _ = await client.ClipRasterAsync(raster, new HonuaClipRasterOptions { BoundaryWkbBase64 = SampleWkbBase64, BoundarySrid = 4326 });
        _ = await client.ReprojectRasterAsync(raster, new HonuaReprojectRasterOptions { TargetSrid = 3857, Resampling = "bilinear" });
        _ = await client.ReclassifyRasterAsync(raster, new HonuaReclassifyRasterOptions
        {
            Remap = "0..10:1;10..20:2",
            DefaultValue = 0,
            DataType = "float32",
            NoData = -9999,
        });

        Assert.Equal(6, calls.Count);
        Assert.Equal("surface.roughness", calls[0].ProcessId);
        Assert.Equal("1", calls[0].Inputs.GetProperty("windowRadius").GetString());
        Assert.Equal("surface.rugosity-tpi", calls[1].ProcessId);
        Assert.Equal("surface.rugosity-tri", calls[2].ProcessId);
        Assert.Equal("raster.clip", calls[3].ProcessId);
        Assert.Equal(SampleWkbBase64, calls[3].Inputs.GetProperty("boundary").GetString());
        Assert.Equal("4326", calls[3].Inputs.GetProperty("boundarySrid").GetString());
        Assert.Equal("raster.reproject", calls[4].ProcessId);
        Assert.Equal("3857", calls[4].Inputs.GetProperty("targetSrid").GetString());
        Assert.Equal("bilinear", calls[4].Inputs.GetProperty("resampling").GetString());
        Assert.Equal("raster.reclassify", calls[5].ProcessId);
        Assert.Equal("0..10:1;10..20:2", calls[5].Inputs.GetProperty("remap").GetString());
        Assert.Equal("0", calls[5].Inputs.GetProperty("defaultValue").GetString());
        Assert.Equal("Float32", calls[5].Inputs.GetProperty("dataType").GetString());
        Assert.Equal("-9999", calls[5].Inputs.GetProperty("noData").GetString());
    }

    [Fact]
    public async Task ExtendedAnalysisTools_ValidateRequiredAndBoundedInputs()
    {
        var client = CreateRecordingClient([]);
        var layer = HonuaLayerReference.FromGeoJson(SampleGeoJson);
        var raster = HonuaRasterReference.FromBase64(SampleRasterBase64);

        await Assert.ThrowsAsync<ArgumentException>(() => client.SplitAsync(layer, new HonuaSplitOptions()));
        await Assert.ThrowsAsync<ArgumentException>(() => client.CalculateStatisticsAsync(layer, new HonuaCalculateStatisticsOptions { Fields = [] }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.FrequencyAsync(layer, new HonuaFrequencyOptions { FrequencyFields = [" "] }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.RoughnessAsync(raster, new HonuaWindowedSurfaceOptions { WindowRadius = 3 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ClipRasterAsync(raster, new HonuaClipRasterOptions { BoundaryWkbBase64 = "not-base64!" }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ClipRasterAsync(raster, new HonuaClipRasterOptions { BoundaryWkbBase64 = SampleWkbBase64, BoundarySrid = 0 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ReprojectRasterAsync(raster, new HonuaReprojectRasterOptions { TargetSrid = -1 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ReprojectRasterAsync(raster, new HonuaReprojectRasterOptions { TargetSrid = 4326, Resampling = "bad" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ReclassifyRasterAsync(raster, new HonuaReclassifyRasterOptions { Remap = "0:1", DataType = "Complex64" }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ReclassifyRasterAsync(raster, new HonuaReclassifyRasterOptions { Remap = "0:1", DefaultValue = double.NaN }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ReclassifyRasterAsync(raster, new HonuaReclassifyRasterOptions { Remap = "0:1", NoData = double.PositiveInfinity }));
    }
}
