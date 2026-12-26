// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using System.Text.Json;
using static Honua.Sdk.Processes.Tests.RecordingProcessesTestFixture;

namespace Honua.Sdk.Processes.Tests;

public sealed class HonuaGeoprocessingSpatialModelsTests
{
    private const string SampleGeoJson = """{"type":"FeatureCollection","features":[]}""";
    private static readonly string SampleRasterBase64 = Convert.ToBase64String("II*\0fake-geotiff"u8.ToArray());

    [Fact]
    public async Task SpatialModelTools_EmitExactCatalogIdsAndParameters()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var catalogLayer = HonuaLayerReference.FromCatalogLayer(42);
        var inlinePoints = HonuaLayerReference.FromGeoJson(SampleGeoJson);
        var raster = HonuaRasterReference.FromBase64(SampleRasterBase64);

        _ = await client.SimplifyLayerAsync(catalogLayer, new HonuaSimplifyLayerOptions { Tolerance = 2.5, PreserveTopology = false });
        _ = await client.EuclideanDistanceAsync(raster, new HonuaEuclideanProximityOptions { MaxDistance = 100, DistUnits = "pixel", TargetValues = [1, 2] });
        _ = await client.EuclideanAllocationAsync(raster);
        _ = await client.InterpolateIdwAsync(inlinePoints, new HonuaIdwInterpolationOptions { ZField = "elev", Power = 3, Smoothing = 0.5, Width = 64, Height = 32 });
        _ = await client.InterpolateKrigingAsync(inlinePoints, new HonuaKrigingInterpolationOptions { Model = "Gaussian", Nugget = 0.1, Sill = 2.0, Range = 10, Srid = 3857 });

        Assert.Equal(5, calls.Count);
        Assert.Equal("generalization.simplify-layer", calls[0].ProcessId);
        Assert.Equal("2.5", calls[0].Inputs.GetProperty("tolerance").GetString());
        Assert.Equal("false", calls[0].Inputs.GetProperty("preserveTopology").GetString());
        Assert.Equal("proximity.euclidean-distance", calls[1].ProcessId);
        Assert.Equal("PIXEL", calls[1].Inputs.GetProperty("distUnits").GetString());
        Assert.Equal("1,2", calls[1].Inputs.GetProperty("values").GetString());
        Assert.Equal("proximity.euclidean-allocation", calls[2].ProcessId);
        Assert.Equal("raster.interpolate-idw", calls[3].ProcessId);
        Assert.Equal(SampleGeoJson, Encoding.UTF8.GetString(Convert.FromBase64String(calls[3].Inputs.GetProperty("points").GetString()!)));
        Assert.Equal("64", calls[3].Inputs.GetProperty("width").GetString());
        Assert.Equal("raster.interpolate-kriging", calls[4].ProcessId);
        Assert.Equal("gaussian", calls[4].Inputs.GetProperty("model").GetString());
        Assert.Equal("3857", calls[4].Inputs.GetProperty("srid").GetString());
    }

    [Fact]
    public async Task ConversionAndImageryTools_EmitExactCatalogIdsAndParameters()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var inlineFeatures = HonuaLayerReference.FromGeoJson(SampleGeoJson);
        var raster = HonuaRasterReference.FromBase64(SampleRasterBase64);

        _ = await client.PolygonizeAsync(raster, new HonuaPolygonizeOptions { Band = 2, Connectedness = 8, FieldName = "CLS" });
        _ = await client.RasterizeAsync(inlineFeatures, new HonuaRasterizeOptions { Attribute = "val", CellSize = 10, NoData = -999 });
        _ = await client.ConvertRasterFormatAsync(raster, new HonuaRasterFormatOptions { TargetFormat = "cog", Compression = "DEFLATE" });
        _ = await client.ConvertRasterReprojectAsync(raster, new HonuaReprojectRasterOptions { TargetSrid = 3857, Resampling = "cubic" });
        _ = await client.ClassifyImageryAsync(raster, new HonuaImageryClassifyOptions { Model = "landcover-v1", Task = "Segmentation", ConfidenceThreshold = 0.75 });

        Assert.Equal(5, calls.Count);
        Assert.Equal("conversion.polygonize", calls[0].ProcessId);
        Assert.Equal("8", calls[0].Inputs.GetProperty("connectedness").GetString());
        Assert.Equal("CLS", calls[0].Inputs.GetProperty("fieldName").GetString());
        Assert.Equal("conversion.rasterize", calls[1].ProcessId);
        Assert.Equal("val", calls[1].Inputs.GetProperty("attribute").GetString());
        Assert.Equal("-999", calls[1].Inputs.GetProperty("nodata").GetString());
        Assert.Equal("conversion.raster-format", calls[2].ProcessId);
        Assert.Equal("COG", calls[2].Inputs.GetProperty("targetFormat").GetString());
        Assert.Equal("conversion.raster-reproject", calls[3].ProcessId);
        Assert.Equal("cubic", calls[3].Inputs.GetProperty("resampling").GetString());
        Assert.Equal("imagery.classify", calls[4].ProcessId);
        Assert.Equal("segmentation", calls[4].Inputs.GetProperty("task").GetString());
        Assert.Equal("0.75", calls[4].Inputs.GetProperty("confidenceThreshold").GetString());
    }

    [Fact]
    public async Task SpatialModelsAndConversion_ValidateBoundsAndExclusiveInputs()
    {
        var client = CreateRecordingClient([]);
        var catalogLayer = HonuaLayerReference.FromCatalogLayer(42);
        var inline = HonuaLayerReference.FromGeoJson(SampleGeoJson);
        var raster = HonuaRasterReference.FromBase64(SampleRasterBase64);

        await Assert.ThrowsAsync<ArgumentException>(() => client.SimplifyLayerAsync(inline, new HonuaSimplifyLayerOptions { Tolerance = 1 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.EuclideanDistanceAsync(raster, new HonuaEuclideanProximityOptions { DistUnits = "METERS" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.InterpolateIdwAsync(catalogLayer));
        await Assert.ThrowsAsync<ArgumentException>(() => client.InterpolateIdwAsync(inline, new HonuaIdwInterpolationOptions { Width = 64 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.InterpolateKrigingAsync(inline, new HonuaKrigingInterpolationOptions { Nugget = 5, Sill = 2 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.PolygonizeAsync(raster, new HonuaPolygonizeOptions { Connectedness = 6 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.RasterizeAsync(inline, new HonuaRasterizeOptions()));
        await Assert.ThrowsAsync<ArgumentException>(() => client.RasterizeAsync(inline, new HonuaRasterizeOptions { BurnValue = 1, Attribute = "a" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ConvertRasterFormatAsync(raster, new HonuaRasterFormatOptions { TargetFormat = "BMP" }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ClassifyImageryAsync(raster, new HonuaImageryClassifyOptions { ConfidenceThreshold = 1.5 }));
    }
}
