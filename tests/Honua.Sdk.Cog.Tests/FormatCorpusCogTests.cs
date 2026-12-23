// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.InteropServices;
using System.Text.Json;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Models;
using Honua.Sdk.Testing;
using Microsoft.Extensions.Options;
using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class FormatCorpusCogTests
{
    private static readonly Uri AssetUri = new("https://assets.example.com/corpus.tif");

    private static readonly string[] FilesThatMayBeRefused = ["default-compression.tif", "zstd.tif"];

    public static TheoryData<string> CogFiles() => [.. CorpusFile.NamesWithExtension(".tif")];

    [Theory]
    [MemberData(nameof(CogFiles))]
    public Task ReadWindowAsync_FileWrittenByAnotherTool_ReturnsTheRecordedSamples(string name)
        => AssertReadsRecordedSamplesAsync(CorpusFile.Get(name));

    [Theory]
    [InlineData("mask.tif", 0)]
    [InlineData("sparse-nodata.tif", 0)]
    [InlineData("deflate.tif", 5000)]
    public async Task ReadWindowAsync_WindowHoldsEmptyPixels_SaysWhichPixelsAreValid(string name, int shiftEast)
    {
        var file = CorpusFile.Get(name);
        var recorded = RecordedBounds(file);

        var window = await ReadWindowAsync(file, recorded with { MinX = recorded.MinX + shiftEast, MaxX = recorded.MaxX + shiftEast });

        var expected = RecordedValidity(file.Expected.GetProperty("window")).Select(valid => valid && shiftEast == 0);
        Assert.Equal(expected, ReportedValidity(window));
    }

    [Fact]
    public async Task RasterClient_SecondBandSelected_ReturnsTheSecondBand()
    {
        var file = CorpusFile.Get("bands.tif");

        var samples = await ReadThroughRasterClientAsync(
            file, WindowReadRequest(file.Expected.GetProperty("window"), file.Crs) with { BandIndexes = [2] });

        Assert.Equal(RecordedBand(file, 1), samples);
    }

    [Theory]
    [InlineData("deflate.tif")]
    [InlineData("web-mercator.tif")]
    public async Task RasterClient_ExtentInDegrees_IsConvertedOrRefused(string name)
    {
        var file = CorpusFile.Get(name);
        var recorded = file.Expected.GetProperty("windowInDegrees");

        short[] samples;
        try
        {
            samples = await ReadThroughRasterClientAsync(file, WindowReadRequest(recorded, "EPSG:4326"));
        }
        catch (NotSupportedException) when (name == "deflate.tif")
        {
            return;
        }

        const int oneRowAndOneColumn = 3;
        var expected = RecordedValues(recorded);
        Assert.Equal(expected.Length, samples.Length);
        for (var index = 0; index < samples.Length; index++)
        {
            Assert.True(
                Math.Abs(samples[index] - expected[index]) <= oneRowAndOneColumn,
                $"Sample {index} was read as {samples[index]} instead of {expected[index]}.");
        }
    }

    [Fact]
    public async Task RasterClient_BilinearResamplingAcrossEmptyPixels_ReturnsTheRecordedSamples()
    {
        var file = CorpusFile.Get("sparse-nodata.tif");
        var recorded = file.Expected.GetProperty("bilinearWindow");

        var samples = await ReadThroughRasterClientAsync(
            file,
            WindowReadRequest(recorded, file.Crs) with { ResamplingMethod = RasterResamplingMethod.Bilinear });

        Assert.Equal(RecordedValues(recorded), samples);
    }

    [Fact]
    public async Task ReadWindowAsync_CoarseWindowOfAMaskedFile_ReadsTheOverviewAndItsMask()
    {
        var file = CorpusFile.Get("mask-overview.tif");
        var recorded = file.Expected.GetProperty("overviewWindow");
        var extent = ExtentOf(recorded, file.Crs);

        var window = await ReadWindowAsync(
            file, new CogBounds { MinX = extent.MinX, MinY = extent.MinY, MaxX = extent.MaxX, MaxY = extent.MaxY });

        var valid = RecordedValidity(recorded);
        Assert.Equal(valid, ReportedValidity(window));
        Assert.Equal(
            ValidOnly(RecordedValues(recorded), valid),
            ValidOnly(MemoryMarshal.Cast<byte, short>(window.RawSamples.Span).ToArray(), valid));
    }

    private static async Task AssertReadsRecordedSamplesAsync(CorpusFile file)
    {
        using var http = new HttpClient(new RangeCogHttpHandler(file.ReadBytes()));
        using var session = HonuaCogSession.Open(AssetUri, new HonuaCogSessionOptions { HttpClient = http });
        var metadata = await session.InspectAsync();

        AssertCrs(file.Crs, metadata);
        AssertBounds(file, metadata.Bounds!);
        var levels = 1 + file.Expected.GetProperty("overviews").GetInt32();
        Assert.True(levels == metadata.Overviews.Count, $"{levels} resolution levels were read as {metadata.Overviews.Count}.");

        CogWindowData window;
        try
        {
            window = await session.ReadWindowAsync(WindowRequest(file, RecordedBounds(file)));
        }
        catch (HonuaCogException error) when (
            error.ErrorCode == "unsupported-compression" && FilesThatMayBeRefused.Contains(file.Name))
        {
            return;
        }

        var valid = RecordedValidity(file.Expected.GetProperty("window"));
        var bandCount = file.Expected.GetProperty("window").GetProperty("bands").GetArrayLength();
        var expected = Enumerable.Range(0, bandCount).SelectMany(band => ValidOnly(RecordedBand(file, band), valid));
        var samples = MemoryMarshal.Cast<byte, short>(window.RawSamples.Span).ToArray();
        Assert.Equal(bandCount * valid.Length, samples.Length);
        Assert.Equal(expected, samples.Chunk(valid.Length).SelectMany(band => ValidOnly(band, valid)));
    }

    private static IEnumerable<short> ValidOnly(short[] band, bool[] valid)
        => band.Zip(valid).Where(pair => pair.Second).Select(pair => pair.First);

    private static IEnumerable<bool> ReportedValidity(CogWindowData window) => window.ValidityMask.ToArray().Select(value => value == 1);

    private static void AssertCrs(string? recorded, CogMetadata metadata)
        => Assert.True(
            recorded == (metadata.HasCustomCrs ? "custom" : $"EPSG:{metadata.Srid}"),
            $"CRS {recorded} was read as EPSG:{metadata.Srid}.");

    private static void AssertBounds(CorpusFile file, CogBounds actual)
    {
        var expected = file.Expected.GetProperty("bounds").EnumerateArray().Select(item => item.GetDouble());
        Assert.Equal(expected, [actual.MinX, actual.MinY, actual.MaxX, actual.MaxY]);
    }

    private static async Task<CogWindowData> ReadWindowAsync(CorpusFile file, CogBounds bounds)
    {
        using var http = new HttpClient(new RangeCogHttpHandler(file.ReadBytes()));
        using var session = HonuaCogSession.Open(AssetUri, new HonuaCogSessionOptions { HttpClient = http });
        return await session.ReadWindowAsync(WindowRequest(file, bounds));
    }

    private static async Task<short[]> ReadThroughRasterClientAsync(CorpusFile file, RasterWindowReadRequest request)
    {
        using var http = new HttpClient(new RangeCogHttpHandler(file.ReadBytes()));
        var options = new HonuaCogClientOptions { BaseAddress = new Uri("https://honua.example.com") };
        var client = new HonuaCogClient(http, Options.Create(options));
        await using var result = await client.ReadWindowAsync(request);
        using var content = new MemoryStream();
        await result.Content.CopyToAsync(content);
        return MemoryMarshal.Cast<byte, short>(content.ToArray()).ToArray();
    }

    private static RasterWindowReadRequest WindowReadRequest(JsonElement recorded, string? crs) => new()
    {
        Source = new SpatialDataSource { DatasetId = AssetUri.ToString() },
        Extent = ExtentOf(recorded, crs),
        Width = recorded.GetProperty("size").GetInt32(),
        Height = recorded.GetProperty("size").GetInt32(),
    };

    private static CogWindowRequest WindowRequest(CorpusFile file, CogBounds bounds)
    {
        var size = file.Expected.GetProperty("window").GetProperty("size").GetInt32();
        return new CogWindowRequest { Bounds = bounds, Width = size, Height = size };
    }

    private static CogBounds RecordedBounds(CorpusFile file)
    {
        var extent = RecordedExtent(file);
        return new CogBounds { MinX = extent.MinX, MinY = extent.MinY, MaxX = extent.MaxX, MaxY = extent.MaxY };
    }

    private static FeatureBoundingBox RecordedExtent(CorpusFile file) => ExtentOf(file.Expected.GetProperty("window"), file.Crs);

    private static FeatureBoundingBox ExtentOf(JsonElement window, string? crs)
    {
        var bounds = window.GetProperty("bounds");
        return new FeatureBoundingBox
        {
            MinX = bounds[0].GetDouble(),
            MinY = bounds[1].GetDouble(),
            MaxX = bounds[2].GetDouble(),
            MaxY = bounds[3].GetDouble(),
            Crs = crs,
        };
    }

    private static short[] RecordedBand(CorpusFile file, int band)
        => [.. file.Expected.GetProperty("window").GetProperty("bands")[band].EnumerateArray().Select(item => item.GetInt16())];

    private static short[] RecordedValues(JsonElement recorded)
        => [.. recorded.GetProperty("values").EnumerateArray().Select(item => item.GetInt16())];

    private static bool[] RecordedValidity(JsonElement recorded)
        => [.. recorded.GetProperty("valid").EnumerateArray().Select(item => item.GetBoolean())];
}
