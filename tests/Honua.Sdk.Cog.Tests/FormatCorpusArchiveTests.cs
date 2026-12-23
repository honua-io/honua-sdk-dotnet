// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Runtime.InteropServices;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.Testing;
using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class FormatCorpusArchiveTests
{
    private static readonly Uri ArchiveUri = new("https://assets.example.com/places.pmtiles");

    private static readonly string[] ReadableZarrStores = ["v3-gzip.zarr", "v2-zlib.zarr"];

    public static TheoryData<string> ReadableStores() => [.. ReadableZarrStores];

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
    public Task PmTiles_ArchiveIsReplacedBetweenReads_ReturnsTheNewTile()
        => ExpectedFailure.WaitingOnAsync("#780", "unsupported compression method", async () =>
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
        });

    [Theory]
    [MemberData(nameof(ReadableStores))]
    public Task Zarr_StoreWrittenByAnotherTool_ReturnsTheRecordedChunk(string name)
        => AssertReadsRecordedChunkAsync(CorpusFile.Get(name));

    [Theory]
    [InlineData("v3-zstd.zarr", "[-47205080, 18694176, 130286080, ")]
    [InlineData("v2-blosc.zarr", "[70451458, 64, 64, 80, ")]
    public Task Zarr_StoreWithAnUnknownCodec_IsRefused(string name, string compressedBytesReadAsValues)
        => ExpectedFailure.WaitingOnAsync(
            "backlog item NET-055", compressedBytesReadAsValues, () => AssertReadsRecordedChunkAsync(CorpusFile.Get(name)));

    private static async Task AssertReadsRecordedChunkAsync(CorpusFile store)
    {
        using var http = new HttpClient(new CogTestHttpHandler(request => Task.FromResult(ServeStoreFile(store, request))));
        var client = new HonuaZarrClient(http);
        var arrayUri = new Uri($"https://assets.example.com/{store.Name}/{store.Expected.GetProperty("array").GetString()}");
        var chunk = store.Expected.GetProperty("chunk").EnumerateArray().Select(item => item.GetInt32()).ToArray();

        ZarrChunkResponse? actual;
        try
        {
            actual = await client.ReadChunkAsync(arrayUri, new ZarrChunkRequest { ChunkCoordinates = chunk });
        }
        catch (NotSupportedException) when (!ReadableZarrStores.Contains(store.Name))
        {
            return;
        }

        var expected = store.Expected.GetProperty("values").EnumerateArray().Select(item => item.GetInt32());
        Assert.Equal(expected, MemoryMarshal.Cast<byte, int>(actual!.Data).ToArray());
    }

    private static HttpResponseMessage ServeStoreFile(CorpusFile store, HttpRequestMessage request)
    {
        var relativePath = request.RequestUri!.AbsolutePath[$"/{store.Name}/".Length..];
        var path = Path.Combine(store.FullPath, relativePath);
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
