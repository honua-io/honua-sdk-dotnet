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
            """{"zarr_format":3,"node_type":"array","shape":[4,8,8],"codecs":["bytes"],"dimension_names":[null,"y","x"]}""")));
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
    [InlineData("""{"zarr_format":3,"node_type":"array","codecs":[]}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array"}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array","codecs":["bytes"],"storage_transformers":[{"name":"encryption"}]}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array","codecs":["bytes"],"chunk_key_encoding":{"name":"fanout"}}""")]
    [InlineData("""{"zarr_format":3,"node_type":"array","codecs":["bytes"],"chunk_key_encoding":"fanout"}""")]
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

    [Theory]
    [InlineData("\"v2\"", "0.1")]
    [InlineData("\"default\"", "c/0/1")]
    public async Task ReadChunkAsync_ChunkKeyEncodingGivenByName_UsesItsKeys(string encoding, string key)
    {
        var chunk = await ReadChunkAsync(
            $$"""{"zarr_format":3,"node_type":"array","shape":[1,2],"data_type":"uint8","chunk_key_encoding":{{encoding}},"chunk_grid":{"name":"regular","configuration":{"chunk_shape":[1,1]} },"codecs":["bytes"]}""",
            [0, 1],
            size: 1);

        Assert.Equal(key, chunk.ChunkKey);
    }

    [Theory]
    [InlineData("\"<U5\"", "[2]", 40)]
    [InlineData("\"<M8[ns]\"", "[1]", 8)]
    [InlineData("\"|b1\"", "[1]", 1)]
    [InlineData("\"|S3\"", "[1]", 3)]
    [InlineData("\">f8\"", "[2,3]", 48)]
    [InlineData("\"<f8\"", "[]", 8)]
    [InlineData("""[["a","<i4"],["b","<f8",[2]],["c",[["d","|u1"]]]]""", "[2]", 42)]
    public Task ReadChunkAsync_Version2Chunk_MustFillItsShape(string dataType, string shape, int size)
        => AssertOnlyAWholeChunkIsReadAsync(
            $$"""{"zarr_format":2,"shape":{{shape}},"chunks":{{shape}},"dtype":{{dataType}},"compressor":null,"filters":null}""", shape, size);

    [Theory]
    [InlineData("\"bool\"", "[3]", 3)]
    [InlineData("\"bfloat16\"", "[3]", 6)]
    [InlineData("\"complex64\"", "[3]", 24)]
    [InlineData("\"complex_float32\"", "[3]", 24)]
    [InlineData("\"complex128\"", "[3]", 48)]
    [InlineData("\"r24\"", "[3]", 9)]
    [InlineData("\"int64\"", "[]", 8)]
    [InlineData("""{"name":"numpy.datetime64","configuration":{"unit":"s","scale_factor":1}}""", "[3]", 24)]
    [InlineData("""{"name":"fixed_length_utf32","configuration":{"length_bytes":20}}""", "[3]", 60)]
    public Task ReadChunkAsync_Version3Chunk_MustFillItsShape(string dataType, string shape, int size)
        => AssertOnlyAWholeChunkIsReadAsync(Version3Array(dataType, shape), shape, size);

    [Fact]
    public async Task ReadChunkAsync_DataTypeTheClientDoesNotKnow_IsNotMeasured()
        => Assert.Equal(5, (await ReadChunkAsync(Version3Array("\"posit32\"", "[3]"), [0], size: 5)).Data.Length);

    [Fact]
    public async Task ReadChunkAsync_BigEndianSingleBytes_AreRead()
        => Assert.Equal(3, (await ReadChunkAsync(
            Version3Array("\"uint8\"", "[3]", """{"name":"bytes","configuration":{"endian":"big"}}"""), [0], size: 3)).Data.Length);

    [Fact]
    public async Task ReadChunkAsync_CoordinateOfAnotherRank_IsRefused()
        => await Assert.ThrowsAsync<ArgumentException>(() => ReadChunkAsync(Version3Array("\"uint8\"", "[3]"), [0, 0], size: 3));

    [Fact]
    public async Task StoreThatForbidsMissingKeys_IsOpenedByTheNameThatExists()
    {
        using var handler = ForbiddenExcept(".zarray", """{"zarr_format":2,"shape":[3],"chunks":[3],"dtype":"|u1","compressor":null,"filters":null}""");
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };
        var client = new HonuaZarrClient(http);
        var tolerant = new HonuaZarrClient(http, new HonuaZarrClientOptions { TreatForbiddenAsMissing = true });
        var chunk = new ZarrChunkRequest { ChunkCoordinates = [0] };

        Assert.Equal(ZarrFormatVersion.V2, (await client.GetMetadataAsync()).Format);
        Assert.Equal(HttpStatusCode.Forbidden, (await Assert.ThrowsAsync<HonuaCogException>(() => client.ReadChunkAsync(chunk))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Assert.ThrowsAsync<HonuaCogException>(() => client.GetAttributesAsync())).StatusCode);
        Assert.Null(await tolerant.ReadChunkAsync(chunk));
        Assert.Equal("{}", (await tolerant.GetAttributesAsync()).GetRawText());
    }

    [Fact]
    public async Task StoreThatForbidsEveryKey_IsNotCalledMissing()
    {
        using var handler = ForbiddenExcept("nothing", "{}");
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };

        var refusal = await Assert.ThrowsAsync<HonuaCogException>(() => new HonuaZarrClient(http).GetMetadataAsync());

        Assert.Equal(HttpStatusCode.Forbidden, refusal.StatusCode);
    }

    private static CogTestHttpHandler ForbiddenExcept(string name, string json) => new(request => Task.FromResult(
        request.RequestUri!.AbsolutePath.EndsWith("/" + name, StringComparison.Ordinal)
            ? JsonResponse(json)
            : new HttpResponseMessage(HttpStatusCode.Forbidden)));

    private static string Version3Array(string dataType, string shape, string codec = "\"bytes\"")
        => $$"""{"zarr_format":3,"node_type":"array","shape":{{shape}},"data_type":{{dataType}},"chunk_grid":{"name":"regular","configuration":{"chunk_shape":{{shape}}} },"codecs":[{{codec}}]}""";

    private static async Task AssertOnlyAWholeChunkIsReadAsync(string metadata, string shape, int size)
    {
        int[] coordinates = [.. JsonSerializer.Deserialize<int[]>(shape)!.Select(_ => 0)];

        Assert.Equal(size, (await ReadChunkAsync(metadata, coordinates, size)).Data.Length);
        await AssertInvalidResponseAsync(() => ReadChunkAsync(metadata, coordinates, size - 1));
    }

    private static async Task<ZarrChunkResponse> ReadChunkAsync(string metadata, int[] coordinates, int size)
    {
        var document = metadata.Contains("\"zarr_format\":3", StringComparison.Ordinal) ? "/zarr.json" : "/.zarray";
        using var handler = new CogTestHttpHandler(request => Task.FromResult(request.RequestUri!.AbsolutePath switch
        {
            var path when path.EndsWith(document, StringComparison.Ordinal) => JsonResponse(metadata),
            var path when path.Contains("/.z", StringComparison.Ordinal) || path.EndsWith("/zarr.json", StringComparison.Ordinal) =>
                new HttpResponseMessage(HttpStatusCode.NotFound),
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[size]) },
        }));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };

        return (await new HonuaZarrClient(http).ReadChunkAsync(new ZarrChunkRequest { ChunkCoordinates = coordinates }))!;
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
