// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Net;
using System.Runtime.InteropServices;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.Testing;
using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class FormatCorpusArchiveTests
{
    private static readonly Uri ArchiveUri = new("https://assets.example.com/places.pmtiles");

    private static readonly Dictionary<string, string> RefusedCodecs = new()
    {
        ["v2-blosc.zarr"] = "blosc",
        ["python-v2-blosc.zarr"] = "blosc",
        ["python-v2-lz4.zarr"] = "lz4",
        ["python-v2-bz2.zarr"] = "bz2",
        ["python-v2-lzma.zarr"] = "lzma",
        ["python-v2-shuffle-gzip.zarr"] = "shuffle",
        ["python-v2-delta-zlib.zarr"] = "delta",
        ["python-v2-delta.zarr"] = "delta",
        ["python-v2-scale-offset.zarr"] = "fixedscaleoffset",
        ["python-v3-blosc.zarr"] = "blosc",
        ["python-v3-big-endian.zarr"] = "bytes",
        ["python-v3-transpose.zarr"] = "transpose",
        ["python-v3-sharded.zarr"] = "sharding_indexed",
        ["python-v3-sharded-gzip.zarr"] = "sharding_indexed",
    };

    public static TheoryData<string> ReadableStores()
        => [.. CorpusFile.NamesWithExtension(".zarr").Where(name => !RefusedCodecs.ContainsKey(name))];

    public static TheoryData<string, string> RefusedStores()
    {
        var stores = new TheoryData<string, string>();
        foreach (var (name, codec) in RefusedCodecs)
        {
            stores.Add(name, codec);
        }

        return stores;
    }

    [Theory]
    [InlineData("original.pmtiles")]
    [InlineData("replaced.pmtiles")]
    public async Task PmTiles_ArchiveWrittenByAnotherTool_ReturnsTheRecordedTiles(string name)
    {
        var file = CorpusFile.Get(name);
        using var http = new HttpClient(new RangeCogHttpHandler(file.ReadBytes()));
        var client = new HonuaPmTilesClient(http);

        foreach (var tile in file.Expected.GetProperty("tiles").EnumerateObject())
        {
            Assert.Equal(tile.Value.GetString(), await ReadTileAsync(client, tile.Name), ignoreCase: true);
        }
    }

    [Fact]
    public async Task PmTiles_ArchiveIsReplacedBetweenReads_ReturnsTheNewTile()
    {
        const string tile = "0/0/0";
        var replacement = CorpusFile.Get("replaced.pmtiles");
        using var original = new HttpMessageInvoker(
            new RangeCogHttpHandler(CorpusFile.Get("original.pmtiles").ReadBytes(), "\"original\""));
        using var replaced = new HttpMessageInvoker(new RangeCogHttpHandler(replacement.ReadBytes(), "\"replaced\""));
        var served = original;
        using var http = new HttpClient(new CogTestHttpHandler((request, token) => served.SendAsync(request, token)));
        var client = new HonuaPmTilesClient(http);
        await ReadTileAsync(client, tile);

        served = replaced;
        var actual = await ReadTileAsync(client, tile);

        Assert.Equal(replacement.Expected.GetProperty("tiles").GetProperty(tile).GetString(), actual, ignoreCase: true);
    }

    [Theory]
    [MemberData(nameof(ReadableStores))]
    public async Task Zarr_StoreWrittenByAnotherTool_ReturnsTheRecordedChunk(string name)
    {
        var store = CorpusFile.Get(name);
        using var http = CreateStoreHttpClient(store);
        var client = new HonuaZarrClient(http);
        var metadata = await client.GetMetadataAsync(ArrayUri(store));

        var actual = await client.ReadChunkAsync(ArrayUri(store), new ZarrChunkRequest { ChunkCoordinates = RecordedChunk(store), Metadata = metadata });

        var recorded = store.Expected.GetProperty("values").EnumerateArray().Select(item => item.GetInt32());
        Assert.Equal(recorded, InRowOrder(ReadElements(actual!.Data, metadata), metadata));
    }

    [Theory]
    [MemberData(nameof(RefusedStores))]
    public async Task Zarr_StoreWithACodecTheClientCannotUndo_IsRefusedByName(string name, string codec)
    {
        var store = CorpusFile.Get(name);
        using var http = CreateStoreHttpClient(store);
        var client = new HonuaZarrClient(http);
        var request = new ZarrChunkRequest { ChunkCoordinates = RecordedChunk(store) };

        var error = await Assert.ThrowsAsync<HonuaCogException>(() => client.ReadChunkAsync(ArrayUri(store), request));

        Assert.Equal("ZARR_CODEC_UNSUPPORTED", error.ErrorCode);
        Assert.Contains($"'{codec}'", error.Message, StringComparison.Ordinal);
        var stored = await client.ReadChunkAsync(ArrayUri(store), request with { Decompress = false });
        Assert.False(stored!.IsDecompressed);
        Assert.Equal(await File.ReadAllBytesAsync(Path.Join(store.FullPath, "height", stored.ChunkKey)), stored.Data);
    }

    [Theory]
    [InlineData("python-v2-delta-zlib.zarr", "delta", "zlib")]
    [InlineData("python-v3-gzip-crc32c.zarr", "bytes", "gzip", "crc32c")]
    public async Task Zarr_Metadata_ListsEveryCodecInTheOrderOfTheWriter(string name, params string[] codecs)
    {
        var store = CorpusFile.Get(name);
        using var http = CreateStoreHttpClient(store);

        var metadata = await new HonuaZarrClient(http).GetMetadataAsync(ArrayUri(store));

        Assert.Equal(codecs, metadata.Codecs);
    }

    [Fact]
    public Task Zarr_ChunkThatDoesNotMatchItsChecksum_IsRefused()
        => AssertDamagedChunkIsRefusedAsync("python-v3-crc32c.zarr", stored => [(byte)(stored[0] ^ 1), .. stored[1..]]);

    [Theory]
    [InlineData("python-v2-default.zarr")]
    [InlineData("python-v2-zlib.zarr")]
    [InlineData("python-v2-gzip.zarr")]
    [InlineData("python-v3-default.zarr")]
    [InlineData("python-v3-zstd-checksum.zarr")]
    [InlineData("python-v3-crc32c.zarr")]
    public Task Zarr_ChunkCutShort_IsRefused(string name)
        => AssertDamagedChunkIsRefusedAsync(name, stored => stored[..(stored.Length / 2)]);

    private static async Task AssertDamagedChunkIsRefusedAsync(string name, Func<byte[], byte[]> damage)
    {
        var store = CorpusFile.Get(name);
        using var http = CreateStoreHttpClient(store);
        var metadata = await new HonuaZarrClient(http).GetMetadataAsync(ArrayUri(store));
        using var damagedHttp = new HttpClient(new CogTestHttpHandler(async request =>
        {
            var stored = await ServeStoreFile(store, request).Content.ReadAsByteArrayAsync();
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(damage(stored)) };
        }));

        var error = await Assert.ThrowsAsync<HonuaCogException>(() => new HonuaZarrClient(damagedHttp).ReadChunkAsync(
            ArrayUri(store), new ZarrChunkRequest { ChunkCoordinates = RecordedChunk(store), Metadata = metadata }));

        Assert.Equal("ZARR_DATA_INVALID", error.ErrorCode);
    }

    private static HttpClient CreateStoreHttpClient(CorpusFile store)
        => new(new CogTestHttpHandler(request => Task.FromResult(ServeStoreFile(store, request))));

    private static Uri ArrayUri(CorpusFile store)
        => new($"https://assets.example.com/{store.Name}/{store.Expected.GetProperty("array").GetString()}");

    private static int[] RecordedChunk(CorpusFile store)
        => [.. store.Expected.GetProperty("chunk").EnumerateArray().Select(item => item.GetInt32())];

    private static int[] ReadElements(byte[] data, ZarrArrayMetadata metadata)
    {
        var elements = MemoryMarshal.Cast<byte, int>(data).ToArray();
        return metadata.DataType!.StartsWith('>') ? Array.ConvertAll(elements, BinaryPrimitives.ReverseEndianness) : elements;
    }

    private static IEnumerable<int> InRowOrder(int[] elements, ZarrArrayMetadata metadata)
    {
        var (rows, columns) = (metadata.Chunks[0], metadata.Chunks[1]);
        return metadata.Order == "F"
            ? elements.Select((_, index) => elements[(index % columns * rows) + (index / columns)])
            : elements;
    }

    private static HttpResponseMessage ServeStoreFile(CorpusFile store, HttpRequestMessage request)
    {
        var relativePath = request.RequestUri!.AbsolutePath[$"/{store.Name}/".Length..];
        var path = Path.Join(store.FullPath, relativePath);
        return File.Exists(path)
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(File.ReadAllBytes(path)) }
            : new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static async Task<string?> ReadTileAsync(HonuaPmTilesClient client, string path)
    {
        var address = path.Split('/').Select(int.Parse).ToArray();
        var tile = await client.GetTileAsync(
            ArchiveUri, new PmTilesTileRequest { Z = address[0], X = address[1], Y = address[2] });
        return tile is null ? null : Convert.ToHexString(tile.Data);
    }
}
