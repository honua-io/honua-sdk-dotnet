// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Internal;
using Honua.Sdk.Cog.Models;
using Microsoft.Extensions.Options;
using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class CogBatch5AdversarialAuditTests
{
    [Fact]
    public void ResolvePixelType_RejectsHeterogeneousBitsPerSample()
    {
        var header = new TiffHeader { Order = ByteOrder.LittleEndian, IsBigTiff = false, FirstIfdOffset = 8 };
        var tags = new Dictionary<int, TiffTagValue>
        {
            [CogTiffGeoMetadata.TagBitsPerSample] = new([8, 16, 8], null, null),
            [CogTiffGeoMetadata.TagSampleFormat] = new([1, 1, 1], null, null),
        };

        var ex = Assert.Throws<HonuaCogException>(() => CogTiffGeoMetadata.ResolvePixelType(header, tags));
        Assert.Equal("unsupported-sample-type", ex.ErrorCode);
    }

    [Fact]
    public void ResolvePixelType_RejectsHeterogeneousSampleFormat()
    {
        var header = new TiffHeader { Order = ByteOrder.LittleEndian, IsBigTiff = false, FirstIfdOffset = 8 };
        var tags = new Dictionary<int, TiffTagValue>
        {
            [CogTiffGeoMetadata.TagBitsPerSample] = new([32, 32, 32], null, null),
            [CogTiffGeoMetadata.TagSampleFormat] = new([1, 3, 1], null, null),
        };

        var ex = Assert.Throws<HonuaCogException>(() => CogTiffGeoMetadata.ResolvePixelType(header, tags));
        Assert.Equal("unsupported-sample-type", ex.ErrorCode);
    }

    [Theory]
    [InlineData("INF", double.PositiveInfinity)]
    [InlineData("-INF", double.NegativeInfinity)]
    public async Task GetRasterMetadataAsync_Float32InfiniteNoData_PreservesInfinity(string noData, double expected)
    {
        var cog = SyntheticCogBuilder.Build(new SyntheticCogSpec
        {
            BitsPerSample = 32,
            SampleFormat = 3,
            NoData = noData,
        });
        using var handler = new CogTestHttpHandler(req => Task.FromResult(BuildRangeResponse(req, cog)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example.test") };
        var client = new HonuaCogClient(http, Options.Create(new HonuaCogClientOptions { BaseAddress = new Uri("https://honua.example.test") }));

        var metadata = await client.GetRasterMetadataAsync(new RasterMetadataRequest
        {
            Source = new SpatialDataSource { DatasetId = "https://honua.example.test/sample.tif" },
            IncludeBands = true,
        });

        var band = Assert.Single(metadata.Bands);
        Assert.Equal(expected, band.NoDataValue);
    }

    private static HttpResponseMessage BuildRangeResponse(HttpRequestMessage req, byte[] cog)
    {
        if (req.Method == HttpMethod.Head)
        {
            var head = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([]) };
            head.Content.Headers.ContentLength = cog.Length;
            head.Headers.AcceptRanges.Add("bytes");
            return head;
        }

        var range = req.Headers.Range!.Ranges.Single();
        var start = (int)range.From!.Value;
        var end = (int)Math.Min(range.To ?? cog.Length - 1, cog.Length - 1);
        var slice = cog[start..(end + 1)];
        var resp = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(slice) };
        resp.Content.Headers.ContentRange = new ContentRangeHeaderValue(start, end, cog.Length);
        resp.Content.Headers.ContentLength = slice.Length;
        return resp;
    }
}
