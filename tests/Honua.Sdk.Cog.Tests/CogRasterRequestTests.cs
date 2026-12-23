// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Microsoft.Extensions.Options;
using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class CogRasterRequestTests
{
    private const byte StoredNoData = 7;

    private static readonly RasterWindowReadRequest DefaultRequest = new()
    {
        Source = new SpatialDataSource { DatasetId = "https://assets.example.com/two-bands.tif" },
        Extent = new FeatureBoundingBox { MinX = 100, MinY = 160, MaxX = 140, MaxY = 200 },
        Width = 4,
        Height = 4,
    };

    private static readonly Dictionary<string, RasterWindowReadRequest> RequestsThatChangeTheResult = new()
    {
        [nameof(RasterWindowReadRequest.Extent)] = DefaultRequest with
        {
            Extent = new FeatureBoundingBox { MinX = 110, MinY = 160, MaxX = 150, MaxY = 200 },
        },
        [nameof(RasterWindowReadRequest.Width)] = DefaultRequest with { Width = 2 },
        [nameof(RasterWindowReadRequest.Height)] = DefaultRequest with { Height = 2 },
        [nameof(RasterWindowReadRequest.BandIndexes)] = DefaultRequest with { BandIndexes = [2] },
        [nameof(RasterWindowReadRequest.NoData)] = DefaultRequest with { NoData = "99" },
        [nameof(RasterWindowReadRequest.ResamplingMethod)] = DefaultRequest with
        {
            Width = 3,
            Height = 3,
            ResamplingMethod = RasterResamplingMethod.Bilinear,
        },
    };

    private static readonly Dictionary<string, RasterWindowReadRequest> RefusedRequests = new()
    {
        [nameof(RasterWindowReadRequest.OutputSpatialReference)] = DefaultRequest with { OutputSpatialReference = "EPSG:4326" },
        [nameof(RasterWindowReadRequest.Format)] = DefaultRequest with { Format = RasterWindowFormat.Png },
        [nameof(RasterWindowReadRequest.Selector)] = DefaultRequest with { Selector = JsonElement.Parse("""{"where":"1=1"}""") },
        [nameof(RasterWindowReadRequest.AdditionalParameters)] = DefaultRequest with
        {
            AdditionalParameters = new Dictionary<string, string?> { ["time"] = "2026" },
        },
        ["ExtentInAnUnsupportedCrs"] = DefaultRequest with { Extent = DefaultRequest.Extent with { Crs = "EPSG:2193" } },
        ["CubicResampling"] = DefaultRequest with { ResamplingMethod = RasterResamplingMethod.Cubic },
        ["MajorityResampling"] = DefaultRequest with { ResamplingMethod = RasterResamplingMethod.Majority },
        ["AverageResampling"] = DefaultRequest with { ResamplingMethod = RasterResamplingMethod.Average },
        ["NoDataPerBand"] = DefaultRequest with { NoData = "1,2" },
        ["NoDataOutsideThePixelType"] = DefaultRequest with { NoData = "-9999" },
        ["FractionalNoData"] = DefaultRequest with { NoData = "1.5" },
    };

    public static TheoryData<string> FieldsThatChangeTheResult() => [.. RequestsThatChangeTheResult.Keys];

    public static TheoryData<string> RefusedFields() => [.. RefusedRequests.Keys];

    [Theory]
    [MemberData(nameof(FieldsThatChangeTheResult))]
    public async Task ReadWindowAsync_FieldIsSet_ChangesTheResult(string field)
    {
        var request = RequestsThatChangeTheResult[field];
        var otherwiseDefault = field == nameof(RasterWindowReadRequest.ResamplingMethod)
            ? request with { ResamplingMethod = RasterResamplingMethod.ProviderDefault }
            : DefaultRequest;

        Assert.NotEqual(await ReadSamplesAsync(otherwiseDefault), await ReadSamplesAsync(request));
    }

    [Theory]
    [MemberData(nameof(RefusedFields))]
    public Task ReadWindowAsync_FieldCannotBeHonoured_IsRefused(string field)
        => Assert.ThrowsAsync<NotSupportedException>(() => ReadSamplesAsync(RefusedRequests[field]));

    [Fact]
    public void EveryFieldOfTheRequest_IsTested()
        => Assert.Empty(typeof(RasterWindowReadRequest).GetProperties()
            .Select(property => property.Name)
            .Except([.. RequestsThatChangeTheResult.Keys, .. RefusedRequests.Keys, nameof(RasterWindowReadRequest.Source)]));

    [Fact]
    public async Task ReadWindowAsync_BandsAreSelected_ReturnsThemInTheRequestedOrder()
    {
        var samples = await ReadSamplesAsync(DefaultRequest with { BandIndexes = [2, 1] });

        Assert.Equal([.. SecondBand, .. FirstBand], samples);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public Task ReadWindowAsync_BandDoesNotExist_Throws(int band)
        => Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => ReadSamplesAsync(DefaultRequest with { BandIndexes = [band] }));

    [Fact]
    public async Task ReadWindowAsync_NoDataIsRequested_ReplacesTheStoredValueAndFillsOutsideTheRaster()
    {
        var samples = await ReadSamplesAsync(DefaultRequest with
        {
            Extent = new FeatureBoundingBox { MinX = 60, MinY = 160, MaxX = 140, MaxY = 200 },
            Width = 8,
            BandIndexes = [1],
            NoData = "99",
        });

        Assert.Equal([99, 99, 99, 99, 99, .. FirstBand[1..4]], samples[..8]);
    }

    [Fact]
    public async Task ReadWindowAsync_NoDataEqualsAStoredSample_MarksThatPixelInvalid()
    {
        using var http = new HttpClient(new RangeCogHttpHandler(TwoBands()));

        await using var result = await CreateClient(http).ReadWindowAsync(
            DefaultRequest with { BandIndexes = [1], NoData = FirstBand[1].ToString(CultureInfo.InvariantCulture) });

        Assert.Equal([0, 0, 1, 1], result.ValidityMask!.Value.ToArray()[..4]);
    }

    [Fact]
    public async Task ReadWindowAsync_ExtentHasNoCrs_IsInTheCrsOfTheRaster()
    {
        using var http = new HttpClient(new RangeCogHttpHandler(TwoBands()));

        await using var result = await CreateClient(http).ReadWindowAsync(DefaultRequest);

        Assert.Equal("EPSG:3857", result.Extent!.Crs);
    }

    [Fact]
    public async Task ReadWindowAsync_PixelsAreEmpty_MarksThemInvalidInTheResult()
    {
        using var http = new HttpClient(new RangeCogHttpHandler(TwoBands()));

        await using var result = await CreateClient(http).ReadWindowAsync(DefaultRequest with { BandIndexes = [2, 1] });

        byte[] firstBandValidity = [0, .. Enumerable.Repeat((byte)1, 15)];
        Assert.Equal([.. Enumerable.Repeat((byte)1, 16), .. firstBandValidity], result.ValidityMask!.Value.ToArray());
    }

    [Fact]
    public async Task ReadWindowAsync_RasterHasACustomCrs_ReadsOnlyExtentsInItsOwnCoordinates()
    {
        using var http = new HttpClient(new RangeCogHttpHandler(TwoBands(geoKeys: [1, 1, 0, 1, 3072, 0, 1, 32767])));
        var client = CreateClient(http);

        await using var result = await client.ReadWindowAsync(DefaultRequest);
        await Assert.ThrowsAsync<NotSupportedException>(() => client.ReadWindowAsync(
            DefaultRequest with { Extent = DefaultRequest.Extent with { Crs = "EPSG:3857" } }));

        Assert.Null(result.Extent!.Crs);
    }

    private static byte[] FirstBand { get; } = [StoredNoData, .. Enumerable.Range(11, 15).Select(value => (byte)value)];

    private static byte[] SecondBand { get; } = [.. Enumerable.Range(110, 16).Select(value => (byte)value)];

    private static byte[] TwoBands(ushort[]? geoKeys = null) => SyntheticCogBuilder.Build(new SyntheticCogSpec
    {
        Width = 4,
        Height = 4,
        BandCount = 2,
        GeoKeys = geoKeys,
        NoData = StoredNoData.ToString(CultureInfo.InvariantCulture),
        Tiles = [[.. FirstBand.Zip(SecondBand).SelectMany(pair => new[] { pair.First, pair.Second })]],
    });

    private static async Task<byte[]> ReadSamplesAsync(RasterWindowReadRequest request)
    {
        using var http = new HttpClient(new RangeCogHttpHandler(TwoBands()));
        await using var result = await CreateClient(http).ReadWindowAsync(request);
        using var content = new MemoryStream();
        await result.Content.CopyToAsync(content);
        return content.ToArray();
    }

    private static HonuaCogClient CreateClient(HttpClient http)
        => new(http, Options.Create(new HonuaCogClientOptions { BaseAddress = new Uri("https://honua.example.com") }));
}
