// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Extensions;
using Honua.Sdk.Cog.Zarr;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class ZarrClientEdgeCaseTests
{
    [Fact]
    public async Task GetMetadataAsync_FallsBackToZgroupAndThrowsNotFoundWhenAllAbsent()
    {
        using var groupHandler = new CogTestHttpHandler(req =>
        {
            if (req.RequestUri!.AbsolutePath.EndsWith("/.zgroup", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse("""{"zarr_format":2}"""));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });
        using var groupHttp = new HttpClient(groupHandler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };
        var groupClient = new HonuaZarrClient(groupHttp);

        var meta = await groupClient.GetMetadataAsync();
        Assert.Equal(ZarrFormatVersion.V2, meta.Format);
        Assert.Equal(ZarrNodeType.Group, meta.NodeType);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            groupClient.ReadChunkAsync(new ZarrChunkRequest { ChunkCoordinates = [0], Metadata = meta }));

        using var emptyHandler = new CogTestHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
        using var emptyHttp = new HttpClient(emptyHandler) { BaseAddress = new Uri("https://data.honua.test/missing.zarr") };
        var emptyClient = new HonuaZarrClient(emptyHttp);

        var ex = await Assert.ThrowsAsync<HonuaCogException>(() => emptyClient.GetMetadataAsync());
        Assert.Equal("ZARR_METADATA_NOT_FOUND", ex.ErrorCode);
        Assert.Null(ex.StatusCode);
        Assert.Equal(HonuaFailureKind.NotFound, ex.FailureKind);
    }

    [Fact]
    public async Task GetMetadataAsync_UnnamedDimension_KeepsTheOtherNamesOnTheirAxes()
    {
        using var handler = new CogTestHttpHandler(_ => Task.FromResult(JsonResponse(
            """{"zarr_format":3,"node_type":"array","shape":[4,8,8],"dimension_names":[null,"y","x"]}""")));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };

        var metadata = await new HonuaZarrClient(http).GetMetadataAsync();

        string?[] expected = [null, "y", "x"];
        Assert.Equal(expected, metadata.DimensionNames);
    }

    [Fact]
    public async Task GetAttributesAsync_WhenAbsent_ReturnsEmptyJsonObject()
    {
        using var handler = new CogTestHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };
        var attrs = await new HonuaZarrClient(http).GetAttributesAsync("var1");
        Assert.Equal(JsonValueKind.Object, attrs.ValueKind);
        Assert.Empty(attrs.EnumerateObject());
    }

    [Fact]
    public async Task ReadChunkAsync_DecompressesZlibAndSupportsRawPassthrough()
    {
        var raw = new byte[] { 11, 22, 33, 44, 55, 66 };
        var zlibPayload = ZlibCompress(raw);
        var v2Meta = new ZarrArrayMetadata
        {
            Format = ZarrFormatVersion.V2,
            NodeType = ZarrNodeType.Array,
            DimensionSeparator = ".",
            Compressor = "zlib",
        };

        using var zlibHandler = new CogTestHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(zlibPayload),
        }));
        using var zlibHttp = new HttpClient(zlibHandler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };
        var chunk = await new HonuaZarrClient(zlibHttp).ReadChunkAsync(new ZarrChunkRequest { ChunkCoordinates = [0, 0], Metadata = v2Meta });
        Assert.NotNull(chunk);
        Assert.True(chunk.IsDecompressed);
        Assert.Equal(raw, chunk.Data);

        var rawOnly = await new HonuaZarrClient(zlibHttp).ReadChunkAsync(new ZarrChunkRequest
        {
            ChunkCoordinates = [0, 0],
            Metadata = v2Meta,
            Decompress = false,
        });
        Assert.False(rawOnly!.IsDecompressed);
        Assert.Equal(zlibPayload, rawOnly.Data);
    }

    [Theory]
    [InlineData("""{"zarr_format":3,"node_type":"array","codecs":[{"configuration":{}}]}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array","codecs":"gzip"}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array","codecs":[],"storage_transformers":[{"name":"encryption"}]}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array","codecs":[],"chunk_key_encoding":{"name":"fanout"}}""")]
    public async Task GetMetadataAsync_LayoutTheClientCannotRead_IsRefused(string metadata)
    {
        using var handler = new CogTestHttpHandler(_ => Task.FromResult(JsonResponse(metadata)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };

        await AssertInvalidResponseAsync(() => new HonuaZarrClient(http).GetMetadataAsync());
    }

    [Theory]
    [InlineData("""{"zarr_format":2,"compressor":{"level":1}}""")]
    [InlineData("""{"zarr_format":2,"compressor":null,"filters":[{"elementsize":4}]}""")]
    [InlineData("""{"zarr_format":2,"compressor":null,"filters":{"id":"delta"}}""")]
    public async Task GetMetadataAsync_Version2CodecWithoutAName_IsRefused(string metadata)
    {
        using var handler = new CogTestHttpHandler(request => Task.FromResult(
            request.RequestUri!.AbsolutePath.EndsWith(".zarray", StringComparison.Ordinal)
                ? JsonResponse(metadata)
                : new HttpResponseMessage(HttpStatusCode.NotFound)));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };

        await AssertInvalidResponseAsync(() => new HonuaZarrClient(http).GetMetadataAsync());
    }

    [Fact]
    public async Task ReadChunkAsync_RejectsCorruptAndOversizedChunks()
    {
        var v2Meta = new ZarrArrayMetadata
        {
            Format = ZarrFormatVersion.V2,
            NodeType = ZarrNodeType.Array,
            DimensionSeparator = ".",
            Compressor = "zlib",
        };

        using var corruptHandler = new CogTestHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent([0x01, 0x02, 0x03]),
        }));
        using var corruptHttp = new HttpClient(corruptHandler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };
        await AssertInvalidResponseAsync(() =>
            new HonuaZarrClient(corruptHttp).ReadChunkAsync(new ZarrChunkRequest { ChunkCoordinates = [0], Metadata = v2Meta }));

        using var bigHandler = new CogTestHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(new byte[256]),
        }));
        using var bigHttp = new HttpClient(bigHandler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };
        var bounded = new HonuaZarrClient(bigHttp, new HonuaZarrClientOptions { MaxChunkBytes = 32 });
        await Assert.ThrowsAsync<HonuaCogException>(() =>
            bounded.ReadChunkAsync(new ZarrChunkRequest
            {
                ChunkCoordinates = [0],
                Metadata = new ZarrArrayMetadata { Format = ZarrFormatVersion.V2, NodeType = ZarrNodeType.Array },
            }));
    }

    [Fact]
    public async Task MalformedJsonNegativeCoordsMissingBaseAddressAndHttpErrors_Throw()
    {
        using var badJsonHandler = new CogTestHttpHandler(_ => Task.FromResult(JsonResponse("{not-valid")));
        using var badJsonHttp = new HttpClient(badJsonHandler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };
        await AssertInvalidResponseAsync(() => new HonuaZarrClient(badJsonHttp).GetMetadataAsync());

        using var arrayJsonHandler = new CogTestHttpHandler(_ => Task.FromResult(JsonResponse("[]")));
        using var arrayJsonHttp = new HttpClient(arrayJsonHandler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };
        await AssertInvalidResponseAsync(() => new HonuaZarrClient(arrayJsonHttp).GetMetadataAsync());

        using var serverErrorHandler = new CogTestHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)
        {
            Content = new StringContent("backend failure", Encoding.UTF8, "text/plain"),
        }));
        using var serverErrorHttp = new HttpClient(serverErrorHandler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };
        var errClient = new HonuaZarrClient(serverErrorHttp);
        var ex = await Assert.ThrowsAsync<HonuaCogException>(() => errClient.GetMetadataAsync());
        Assert.Equal(HttpStatusCode.InternalServerError, ex.StatusCode);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => errClient.ReadChunkAsync(new ZarrChunkRequest
        {
            ChunkCoordinates = [-1, 0],
            Metadata = new ZarrArrayMetadata { Format = ZarrFormatVersion.V3, NodeType = ZarrNodeType.Array },
        }));

        using var noBaseHttp = new HttpClient(serverErrorHandler);
        await Assert.ThrowsAsync<InvalidOperationException>(() => new HonuaZarrClient(noBaseHttp).GetMetadataAsync());
    }

    [Fact]
    public async Task CancellationAndDiRetry_BehaveDeterministically()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var cancelHandler = new CogTestHttpHandler((_, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(JsonResponse("""{"zarr_format":3,"node_type":"group"}"""));
        });
        using var cancelHttp = new HttpClient(cancelHandler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new HonuaZarrClient(cancelHttp).GetMetadataAsync(cancellationToken: cts.Token));

        var attempts = 0;
        var services = new ServiceCollection();
        services.AddHonuaZarr(o =>
        {
            o.BaseAddress = new Uri("https://data.honua.test/store.zarr");
            o.RetryCount = 1;
            o.PrimaryHttpMessageHandlerFactory = () => new CogTestHttpHandler(_ =>
            {
                if (Interlocked.Increment(ref attempts) == 1)
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                }

                return Task.FromResult(JsonResponse("""{"zarr_format":3,"node_type":"group"}"""));
            });
        });
        using var provider = services.BuildServiceProvider();
        var meta = await provider.GetRequiredService<IHonuaZarrClient>().GetMetadataAsync();
        Assert.Equal(ZarrFormatVersion.V3, meta.Format);
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task ConcurrentChunkReads_CompleteIndependently()
    {
        var concurrentMeta = new ZarrArrayMetadata { Format = ZarrFormatVersion.V3, NodeType = ZarrNodeType.Array };
        using var concurrentHandler = new CogTestHttpHandler(req => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes(req.RequestUri!.AbsolutePath)),
        }));
        using var concurrentHttp = new HttpClient(concurrentHandler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };
        var concurrentClient = new HonuaZarrClient(concurrentHttp);

        var results = await Task.WhenAll(
            Enumerable.Range(0, 6).Select(i => concurrentClient.ReadChunkAsync(new ZarrChunkRequest { ChunkCoordinates = [i], Metadata = concurrentMeta })));
        Assert.Equal(6, results.Length);
        Assert.All(results, r => Assert.NotNull(r));
    }

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    private static byte[] ZlibCompress(byte[] input)
    {
        using var ms = new MemoryStream();
        using (var zlib = new ZLibStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        {
            zlib.Write(input);
        }

        return ms.ToArray();
    }

    private static async Task AssertInvalidResponseAsync(Func<Task> call)
    {
        var failure = await Assert.ThrowsAsync<HonuaCogException>(call);
        Assert.Null(failure.StatusCode);
        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
    }
}
