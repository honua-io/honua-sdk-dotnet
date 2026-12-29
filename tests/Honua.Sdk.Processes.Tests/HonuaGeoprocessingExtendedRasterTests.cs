// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using static Honua.Sdk.Processes.Tests.RecordingProcessesTestFixture;

namespace Honua.Sdk.Processes.Tests;

public sealed class HonuaGeoprocessingExtendedRasterTests
{
    private static readonly string SampleRasterBase64 = Convert.ToBase64String("II*\0fake-geotiff"u8.ToArray());

    [Fact]
    public async Task ExtendedRasterAndSurfaceTools_EmitExactCatalogProcessIdsAndParameters()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var rasterA = HonuaRasterReference.FromBase64(SampleRasterBase64);
        var rasterB = HonuaRasterReference.FromBytes("II*\0second-tile"u8.ToArray());

        _ = await client.AspectAsync(rasterA);
        _ = await client.HillshadeAsync(rasterA, new HonuaHillshadeOptions { Azimuth = 270, Altitude = 35, ZFactor = 2.0 });
        _ = await client.RasterStatisticsAsync(rasterA, new HonuaRasterBandsOptions { Bands = [1, 3] });
        _ = await client.RasterHistogramAsync(rasterA);
        _ = await client.MosaicAsync(new HonuaMosaicRequest { Sources = [rasterA, rasterB], Operator = "first", Resampling = "cubic" });
        _ = await client.ResampleAsync(rasterA, new HonuaResampleOptions { CellSize = 10, CellSizeY = 20, Resampling = "lanczos" });

        Assert.Equal(6, calls.Count);
        Assert.Equal("surface.aspect", calls[0].ProcessId);
        Assert.Equal("surface.hillshade", calls[1].ProcessId);
        Assert.Equal("270", calls[1].Inputs.GetProperty("azimuth").GetString());
        Assert.Equal("35", calls[1].Inputs.GetProperty("altitude").GetString());
        Assert.Equal("2", calls[1].Inputs.GetProperty("zFactor").GetString());
        Assert.Equal("raster.statistics", calls[2].ProcessId);
        Assert.Equal("1,3", calls[2].Inputs.GetProperty("bands").GetString());
        Assert.Equal("raster.histogram", calls[3].ProcessId);
        Assert.Equal("raster.mosaic", calls[4].ProcessId);
        Assert.Equal("first", calls[4].Inputs.GetProperty("operator").GetString());
        Assert.Equal("cubic", calls[4].Inputs.GetProperty("resampling").GetString());
        Assert.Equal(2, calls[4].Inputs.GetProperty("sources").GetString()!.Split('|').Length);
        Assert.Equal("raster.resample", calls[5].ProcessId);
        Assert.Equal("10", calls[5].Inputs.GetProperty("cellSize").GetString());
        Assert.Equal("20", calls[5].Inputs.GetProperty("cellSizeY").GetString());
        Assert.Equal("lanczos", calls[5].Inputs.GetProperty("resampling").GetString());
    }

    [Fact]
    public async Task ExtendedRasterTools_ValidateBoundsAndAllowedValues()
    {
        var client = CreateRecordingClient([]);
        var raster = HonuaRasterReference.FromBase64(SampleRasterBase64);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.HillshadeAsync(raster, new HonuaHillshadeOptions { Azimuth = 400 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.HillshadeAsync(raster, new HonuaHillshadeOptions { Altitude = -5 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.RasterStatisticsAsync(raster, new HonuaRasterBandsOptions { Bands = [0] }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.MosaicAsync(new HonuaMosaicRequest { Sources = [raster] }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.MosaicAsync(new HonuaMosaicRequest { Sources = [raster, raster], Operator = "mean" }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ResampleAsync(raster, new HonuaResampleOptions { CellSize = 5, Resampling = "bad" }));
    }
}
