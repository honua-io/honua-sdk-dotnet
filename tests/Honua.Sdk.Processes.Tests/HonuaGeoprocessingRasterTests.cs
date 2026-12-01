// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Processes;
using static Honua.Sdk.Processes.Tests.RecordingProcessesTestFixture;

namespace Honua.Sdk.Processes.Tests;

public sealed class HonuaGeoprocessingRasterTests
{
    private const string SampleZonesCollection = """
        {"type":"FeatureCollection","features":[{"type":"Feature","properties":{"zone":"A"},"geometry":{"type":"Polygon","coordinates":[[[-157.9,21.2],[-157.8,21.2],[-157.8,21.4],[-157.9,21.4],[-157.9,21.2]]]}}]}
        """;

    private static readonly string SampleRasterBase64 = Convert.ToBase64String("II*\0fake-geotiff"u8.ToArray());

    [Fact]
    public async Task RasterTools_EmitExactCatalogProcessIdsAndParameters()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var inlineRaster = HonuaRasterReference.FromBase64(SampleRasterBase64);
        var bytesRaster = HonuaRasterReference.FromBytes("II*\0band-b"u8.ToArray());
        var catalogRaster = HonuaRasterReference.FromCatalogLayer(42);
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

        Assert.Equal(3, calls.Count);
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
    }

    [Fact]
    public async Task SurfaceTools_EmitExactCatalogProcessIdsAndParameters()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var inlineRaster = HonuaRasterReference.FromBase64(SampleRasterBase64);
        var catalogRaster = HonuaRasterReference.FromCatalogLayer(42);
        var registeredRaster = HonuaRasterReference.FromRasterId(9001);

        _ = await client.ViewshedAsync(registeredRaster, new HonuaViewshedOptions
        {
            ObserverX = -157.86,
            ObserverY = 21.31,
            ObserverHeight = 15,
            TargetHeight = 2,
            MaxDistance = 5000
        });
        _ = await client.SlopeAsync(inlineRaster, new HonuaSlopeOptions { Units = "percent", ZFactor = 1.5 });
        _ = await client.SlopeAsync(inlineRaster);
        _ = await client.ContourAsync(catalogRaster, new HonuaContourOptions { Interval = 10, BaseElevation = 0 });

        Assert.Equal(4, calls.Count);
        Assert.Equal("surface.viewshed", calls[0].ProcessId);
        Assert.Equal("9001", calls[0].Inputs.GetProperty("rasterId").GetString());
        Assert.Equal(-157.86, double.Parse(calls[0].Inputs.GetProperty("observerX").GetString()!, CultureInfo.InvariantCulture));
        Assert.Equal(21.31, double.Parse(calls[0].Inputs.GetProperty("observerY").GetString()!, CultureInfo.InvariantCulture));
        Assert.Equal("15", calls[0].Inputs.GetProperty("observerHeight").GetString());
        Assert.Equal("2", calls[0].Inputs.GetProperty("targetHeight").GetString());
        Assert.Equal("5000", calls[0].Inputs.GetProperty("maxDistance").GetString());

        Assert.Equal("surface.slope", calls[1].ProcessId);
        Assert.Equal("percent", calls[1].Inputs.GetProperty("units").GetString());
        Assert.Equal("1.5", calls[1].Inputs.GetProperty("zFactor").GetString());
        Assert.Equal("surface.slope", calls[2].ProcessId);

        Assert.Equal("surface.contour", calls[3].ProcessId);
        Assert.Equal("42", calls[3].Inputs.GetProperty("layerId").GetString());
        Assert.Equal("10", calls[3].Inputs.GetProperty("interval").GetString());
        Assert.Equal("0", calls[3].Inputs.GetProperty("base").GetString());
    }

    [Fact]
    public async Task SpectralIndexPresets_EmitExpectedInputs()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var band = HonuaRasterReference.FromBase64(SampleRasterBase64);

        _ = await client.SpectralIndexAsync(new HonuaSpectralIndexRequest { Index = "NDVI", Red = band, Nir = band });
        _ = await client.SpectralIndexAsync(new HonuaSpectralIndexRequest { Index = "NDWI", Green = band, Nir = band });
        _ = await client.SpectralIndexAsync(new HonuaSpectralIndexRequest { Index = "NDBI", Swir = band, Nir = band });
        _ = await client.SpectralIndexAsync(new HonuaSpectralIndexRequest { Index = "EVI", Red = band, Nir = band, Blue = band });

        Assert.Equal(4, calls.Count);
        Assert.Equal("NDVI", calls[0].Inputs.GetProperty("index").GetString());
        Assert.Equal("NDWI", calls[1].Inputs.GetProperty("index").GetString());
        Assert.Equal("NDBI", calls[2].Inputs.GetProperty("index").GetString());
        Assert.Equal("EVI", calls[3].Inputs.GetProperty("index").GetString());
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
            inlineRaster, new HonuaZonalStatisticsRequest { Zones = HonuaLayerReference.FromCatalogLayer(5) }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.MapAlgebraAsync(
            new HonuaMapAlgebraRequest { Sources = [], Expression = "A" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.MapAlgebraAsync(
            new HonuaMapAlgebraRequest { Sources = [catalogRaster], Expression = "A" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SpectralIndexAsync(
            new HonuaSpectralIndexRequest { Index = "NDVI", Red = inlineRaster }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SpectralIndexAsync(
            new HonuaSpectralIndexRequest { Index = "EVI", Red = inlineRaster, Nir = inlineRaster }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SpectralIndexAsync(
            new HonuaSpectralIndexRequest { Index = "UNKNOWN", Nir = inlineRaster, Red = inlineRaster }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.SpectralIndexAsync(
            new HonuaSpectralIndexRequest { Index = "SAVI", Red = inlineRaster, Nir = inlineRaster, SoilFactor = 1.5 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ViewshedAsync(
            inlineRaster, new HonuaViewshedOptions { ObserverX = 0, ObserverY = 0, ObserverHeight = -1 }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.SlopeAsync(
            inlineRaster, new HonuaSlopeOptions { Units = "radians" }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ContourAsync(
            inlineRaster, new HonuaContourOptions { Interval = 0 }));
    }
}
