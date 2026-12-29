// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Zarr;
using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class ZarrMetadataBoundsTests
{
    [Theory]
    [InlineData("""{"zarr_format":3,"node_type":"array","shape":[-1,4],"codecs":["bytes"]}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array","shape":[4,"bad"],"codecs":["bytes"]}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array","shape":[4,2.5],"codecs":["bytes"]}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array","shape":"4x4","codecs":["bytes"]}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array","shape":[4,4],"chunk_grid":{"name":"regular","configuration":{"chunk_shape":[0,4]}},"codecs":["bytes"]}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array","shape":[4,4],"chunk_grid":{"name":"regular","configuration":{"chunk_shape":[-2,4]}},"codecs":["bytes"]}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array","shape":[4,4],"chunk_grid":{"name":"regular","configuration":{"chunk_shape":[4,"bad"]}},"codecs":["bytes"]}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array","shape":[4,4],"chunk_grid":{"name":"regular","configuration":{"chunk_shape":[2147483648,4]}},"codecs":["bytes"]}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array","shape":[4,4],"chunk_grid":{"name":"regular","configuration":{"chunk_shape":4}},"codecs":["bytes"]}""")]
    public async Task GetMetadataAsync_V3InvalidShapeOrChunkShape_ThrowsInvalidResponse(string json)
    {
        using var handler = new CogTestHttpHandler(_ => Task.FromResult(JsonResponse(json)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };

        var failure = await Assert.ThrowsAsync<HonuaCogException>(() => new HonuaZarrClient(http).GetMetadataAsync());

        Assert.Null(failure.StatusCode);
        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
    }

    [Theory]
    [InlineData("""{"zarr_format":2,"shape":[-4,8],"chunks":[4,4],"dtype":"<f4","compressor":null}""")]
    [InlineData("""{"zarr_format":2,"shape":[8,8],"chunks":[0,4],"dtype":"<f4","compressor":null}""")]
    [InlineData("""{"zarr_format":2,"shape":[8,8],"chunks":[-4,4],"dtype":"<f4","compressor":null}""")]
    [InlineData("""{"zarr_format":2,"shape":[8,8],"chunks":[4,"x"],"dtype":"<f4","compressor":null}""")]
    [InlineData("""{"zarr_format":2,"shape":[8,8],"chunks":[2147483648,4],"dtype":"<f4","compressor":null}""")]
    [InlineData("""{"zarr_format":2,"shape":[8,8],"chunks":"invalid","dtype":"<f4","compressor":null}""")]
    public async Task GetMetadataAsync_V2InvalidShapeOrChunks_ThrowsInvalidResponse(string json)
    {
        using var handler = new CogTestHttpHandler(request => Task.FromResult(
            request.RequestUri!.AbsolutePath.EndsWith("/.zarray", StringComparison.Ordinal)
                ? JsonResponse(json)
                : new HttpResponseMessage(HttpStatusCode.NotFound)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };

        var failure = await Assert.ThrowsAsync<HonuaCogException>(() => new HonuaZarrClient(http).GetMetadataAsync());

        Assert.Null(failure.StatusCode);
        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
    }

    [Fact]
    public async Task GetMetadataAsync_ExcessiveDimensionRank_ThrowsInvalidResponse()
    {
        var oversizedDims = string.Join(",", Enumerable.Repeat("1", 65));
        var json = $$"""{"zarr_format":3,"node_type":"array","shape":[{{oversizedDims}}],"codecs":["bytes"]}""";
        using var handler = new CogTestHttpHandler(_ => Task.FromResult(JsonResponse(json)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };

        var failure = await Assert.ThrowsAsync<HonuaCogException>(() => new HonuaZarrClient(http).GetMetadataAsync());

        Assert.Null(failure.StatusCode);
        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
    }

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };
}
