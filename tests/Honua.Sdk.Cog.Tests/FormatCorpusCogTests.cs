// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.InteropServices;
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

    private static readonly string[] MembersThatDoNotReportValidity =
    [
        nameof(CogWindowData.Width), nameof(CogWindowData.Height), nameof(CogWindowData.BandCount), nameof(CogWindowData.PixelType),
        nameof(CogWindowData.Bounds), nameof(CogWindowData.Crs), nameof(CogWindowData.RawSamples), nameof(CogWindowData.Transfer),
    ];

    private static readonly Dictionary<string, (string Issue, string Symptom)> KnownGaps = new()
    {
        ["custom-crs.tif"] = ("#778", "CRS custom was read as EPSG:4269"),
        ["mask.tif"] = ("#778", "Actual:   2"),
        ["pixel-is-point.tif"] = ("#778", "[600005, 2397435, 602565, 2399995]"),
    };

    public static TheoryData<string> CogFiles() => [.. CorpusFile.NamesWithExtension(".tif")];

    [Theory]
    [MemberData(nameof(CogFiles))]
    public Task ReadWindowAsync_FileWrittenByAnotherTool_ReturnsTheRecordedSamples(string name)
        => KnownGaps.TryGetValue(name, out var gap)
            ? ExpectedFailure.WaitingOnAsync(gap.Issue, gap.Symptom, () => AssertReadsRecordedSamplesAsync(CorpusFile.Get(name)))
            : AssertReadsRecordedSamplesAsync(CorpusFile.Get(name));

    [Theory]
    [InlineData("mask.tif", 0, "Decoded COG tile is shorter than expected")]
    [InlineData("sparse-nodata.tif", 0, "does not say which pixels are valid")]
    [InlineData("deflate.tif", 5000, "does not say which pixels are valid")]
    public Task ReadWindowAsync_WindowHoldsEmptyPixels_SaysWhichPixelsAreValid(string name, double shiftEast, string symptom)
        => ExpectedFailure.WaitingOnAsync("#778", symptom, async () =>
        {
            var file = CorpusFile.Get(name);
            var recorded = RecordedBounds(file);

            var window = await ReadWindowAsync(file, recorded with { MinX = recorded.MinX + shiftEast, MaxX = recorded.MaxX + shiftEast });

            Assert.True(
                window.GetType().GetProperties().Any(property => !MembersThatDoNotReportValidity.Contains(property.Name)),
                "The window does not say which pixels are valid.");
        });

    [Fact]
    public Task RasterClient_SecondBandSelected_ReturnsTheSecondBand()
        => ExpectedFailure.WaitingOnAsync("#779", "Assert.Equal() Failure", async () =>
        {
            var file = CorpusFile.Get("bands.tif");

            var samples = await ReadThroughRasterClientAsync(file, RecordedExtent(file), bandIndexes: [2]);

            Assert.Equal(RecordedBand(file, 1), samples);
        });

    [Fact]
    public Task RasterClient_ExtentInAnotherCrs_IsConvertedOrRefused()
        => ExpectedFailure.WaitingOnAsync("#779", "Assert.Equal() Failure", async () =>
        {
            var file = CorpusFile.Get("deflate.tif");
            var extent = new FeatureBoundingBox { MinX = -158.03, MinY = 21.69, MaxX = -158.02, MaxY = 21.7, Crs = "EPSG:4326" };

            short[] samples;
            try
            {
                samples = await ReadThroughRasterClientAsync(file, extent, bandIndexes: null);
            }
            catch (NotSupportedException)
            {
                return;
            }

            Assert.Equal(samples.Length, samples.Count(sample => sample > 0));
        });

    private static async Task AssertReadsRecordedSamplesAsync(CorpusFile file)
    {
        using var http = new HttpClient(new RangeCogHttpHandler(file.ReadBytes()));
        using var session = HonuaCogSession.Open(AssetUri, new HonuaCogSessionOptions { HttpClient = http });
        var metadata = await session.InspectAsync();

        AssertCrs(file.Crs, metadata.Srid);
        AssertBounds(file, metadata.Bounds!);
        Assert.Equal(1 + file.Expected.GetProperty("overviews").GetInt32(), metadata.Overviews.Count);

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

        var valid = file.Expected.GetProperty("window").GetProperty("valid").EnumerateArray().Select(item => item.GetBoolean());
        var bandCount = file.Expected.GetProperty("window").GetProperty("bands").GetArrayLength();
        var expected = Enumerable.Range(0, bandCount).SelectMany(band => ValidOnly(RecordedBand(file, band)));
        var samples = MemoryMarshal.Cast<byte, short>(window.RawSamples.Span).ToArray();
        Assert.Equal(expected, samples.Chunk(samples.Length / bandCount).SelectMany(ValidOnly));

        IEnumerable<short> ValidOnly(short[] band) => band.Zip(valid).Where(pair => pair.Second).Select(pair => pair.First);
    }

    private static void AssertCrs(string? recorded, int? srid)
        => Assert.True(
            recorded == (srid is null ? "custom" : $"EPSG:{srid}"),
            $"CRS {recorded} was read as EPSG:{srid}.");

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

    private static async Task<short[]> ReadThroughRasterClientAsync(
        CorpusFile file, FeatureBoundingBox extent, IReadOnlyList<int>? bandIndexes)
    {
        using var http = new HttpClient(new RangeCogHttpHandler(file.ReadBytes()));
        var options = new HonuaCogClientOptions { BaseAddress = new Uri("https://honua.example.com") };
        var client = new HonuaCogClient(http, Options.Create(options));
        var size = file.Expected.GetProperty("window").GetProperty("size").GetInt32();
        await using var result = await client.ReadWindowAsync(new RasterWindowReadRequest
        {
            Source = new SpatialDataSource { DatasetId = AssetUri.ToString() },
            Extent = extent,
            Width = size,
            Height = size,
            BandIndexes = bandIndexes ?? [],
        });
        using var content = new MemoryStream();
        await result.Content.CopyToAsync(content);
        return MemoryMarshal.Cast<byte, short>(content.ToArray()).ToArray();
    }

    private static CogWindowRequest WindowRequest(CorpusFile file, CogBounds bounds)
    {
        var size = file.Expected.GetProperty("window").GetProperty("size").GetInt32();
        return new CogWindowRequest { Bounds = bounds, Width = size, Height = size };
    }

    private static CogBounds RecordedBounds(CorpusFile file)
    {
        var bounds = file.Expected.GetProperty("window").GetProperty("bounds");
        return new CogBounds
        {
            MinX = bounds[0].GetDouble(),
            MinY = bounds[1].GetDouble(),
            MaxX = bounds[2].GetDouble(),
            MaxY = bounds[3].GetDouble(),
        };
    }

    private static FeatureBoundingBox RecordedExtent(CorpusFile file)
    {
        var bounds = RecordedBounds(file);
        return new FeatureBoundingBox { MinX = bounds.MinX, MinY = bounds.MinY, MaxX = bounds.MaxX, MaxY = bounds.MaxY, Crs = file.Crs };
    }

    private static short[] RecordedBand(CorpusFile file, int band)
        => [.. file.Expected.GetProperty("window").GetProperty("bands")[band].EnumerateArray().Select(item => item.GetInt16())];
}
