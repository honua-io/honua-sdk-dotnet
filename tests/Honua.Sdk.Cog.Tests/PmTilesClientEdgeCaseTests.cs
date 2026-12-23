// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Extensions;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.PmTiles.Internal;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class PmTilesClientEdgeCaseTests
{
    [Fact]
    public async Task HeaderParsing_RejectsTruncatedInvalidMagicAndUnsupportedVersion()
    {
        var url = new Uri("https://cdn.honua.test/bad.pmtiles");

        using var shortHandler = new CogTestHttpHandler(_ => Task.FromResult(ByteResponse(new byte[32])));
        using var shortHttp = new HttpClient(shortHandler);
        await AssertInvalidResponseAsync(() => new HonuaPmTilesClient(shortHttp).GetHeaderAsync(url));

        var badMagic = new byte[PmTilesBinaryCodec.HeaderSize];
        "NOTPMT!"u8.CopyTo(badMagic);
        using var magicHandler = new CogTestHttpHandler(_ => Task.FromResult(ByteResponse(badMagic)));
        using var magicHttp = new HttpClient(magicHandler);
        await AssertInvalidResponseAsync(() => new HonuaPmTilesClient(magicHttp).GetHeaderAsync(url));

        var badVersion = new byte[PmTilesBinaryCodec.HeaderSize];
        "PMTiles"u8.CopyTo(badVersion);
        badVersion[7] = 2;
        using var verHandler = new CogTestHttpHandler(_ => Task.FromResult(ByteResponse(badVersion)));
        using var verHttp = new HttpClient(verHandler);
        await AssertInvalidResponseAsync(() => new HonuaPmTilesClient(verHttp).GetHeaderAsync(url));
    }

    [Fact]
    public async Task ZoomOutOfRangeEmptyMetadataAndDecompressFalse_BehaveAsSpecified()
    {
        var rawTile = "tile-content"u8.ToArray();
        var gzippedTile = GzipCompress(rawTile);
        var archive = BuildArchive(new EdgeArchiveSpec(
            MinZoom: 2,
            MaxZoom: 4,
            Z: 2,
            X: 1,
            Y: 1,
            EncodedTile: gzippedTile,
            TileCompression: PmTilesCompression.Gzip,
            MetadataJson: string.Empty));

        using var handler = CreateRangeHandler(archive);
        using var http = new HttpClient(handler);
        var client = new HonuaPmTilesClient(http);
        var url = new Uri("https://cdn.honua.test/zoomed.pmtiles");

        Assert.Null(await client.GetTileAsync(url, new PmTilesTileRequest { Z = 1, X = 0, Y = 0 }));
        Assert.Null(await client.GetTileAsync(url, new PmTilesTileRequest { Z = 5, X = 0, Y = 0 }));

        var metadata = await client.GetMetadataAsync(url);
        Assert.Equal(JsonValueKind.Object, metadata.ValueKind);
        Assert.Empty(metadata.EnumerateObject());

        var rawResp = await client.GetTileAsync(url, new PmTilesTileRequest { Z = 2, X = 1, Y = 1, Decompress = false });
        Assert.NotNull(rawResp);
        Assert.False(rawResp.IsDecompressed);
        Assert.Equal(gzippedTile, rawResp.Data);
    }

    [Fact]
    public async Task BrotliDecompressionAndOversizedTileBounds_WorkCorrectly()
    {
        var rawTile = "brotli-tile-data"u8.ToArray();
        var brotliTile = BrotliCompress(rawTile);
        var archive = BuildArchive(new EdgeArchiveSpec(0, 4, 0, 0, 0, brotliTile, PmTilesCompression.Brotli, """{"format":"mvt"}"""));

        using var handler = CreateRangeHandler(archive);
        using var http = new HttpClient(handler);
        var url = new Uri("https://cdn.honua.test/brotli.pmtiles");

        var tile = await new HonuaPmTilesClient(http).GetTileAsync(url, new PmTilesTileRequest { Z = 0, X = 0, Y = 0 });
        Assert.NotNull(tile);
        Assert.True(tile.IsDecompressed);
        Assert.Equal(rawTile, tile.Data);

        var tinyClient = new HonuaPmTilesClient(http, new HonuaPmTilesClientOptions { MaxTileBytes = 4 });
        await AssertInvalidResponseAsync(() =>
            tinyClient.GetTileAsync(url, new PmTilesTileRequest { Z = 0, X = 0, Y = 0 }));
    }

    [Fact]
    public async Task HttpErrorsAndCancellation_PropagateExpectedExceptions()
    {
        var url = new Uri("https://cdn.honua.test/err.pmtiles");
        using var errorHandler = new CogTestHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden)));
        using var errorHttp = new HttpClient(errorHandler);
        var ex = await Assert.ThrowsAsync<HonuaCogException>(() => new HonuaPmTilesClient(errorHttp).GetHeaderAsync(url));
        Assert.Equal(HttpStatusCode.Forbidden, ex.StatusCode);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var cancelHandler = new CogTestHttpHandler((_, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(ByteResponse([]));
        });
        using var cancelHttp = new HttpClient(cancelHandler);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new HonuaPmTilesClient(cancelHttp).GetHeaderAsync(url, cts.Token));
    }

    [Fact]
    public async Task ConcurrentReadsAndDiRetry_BehaveDeterministically()
    {
        var url = new Uri("https://cdn.honua.test/concurrent.pmtiles");
        var rawTile = "concurrent-tile"u8.ToArray();
        var archive = BuildArchive(new EdgeArchiveSpec(0, 4, 0, 0, 0, rawTile, PmTilesCompression.None, "{}"));
        using var concurrentHandler = new CogTestHttpHandler(req => ServeRange(req, archive));
        using var concurrentHttp = new HttpClient(concurrentHandler);
        var concurrentClient = new HonuaPmTilesClient(concurrentHttp);

        var tiles = await Task.WhenAll(
            Enumerable.Range(0, 6).Select(_ => concurrentClient.GetTileAsync(url, new PmTilesTileRequest { Z = 0, X = 0, Y = 0 })));
        Assert.All(tiles, t => Assert.Equal(rawTile, t!.Data));

        var retryAttempts = 0;
        var services = new ServiceCollection();
        services.AddHonuaPmTiles(o =>
        {
            o.BaseAddress = new Uri("https://cdn.honua.test");
            o.RetryCount = 1;
            o.PrimaryHttpMessageHandlerFactory = () => new CogTestHttpHandler(req =>
            {
                if (Interlocked.Increment(ref retryAttempts) == 1)
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                }

                return ServeRange(req, archive);
            });
        });
        using var provider = services.BuildServiceProvider();
        var header = await provider.GetRequiredService<IHonuaPmTilesClient>().GetHeaderAsync(url);
        Assert.Equal(3, header.SpecVersion);
        Assert.Equal(2, retryAttempts);
    }

    private static HttpResponseMessage ByteResponse(byte[] bytes) => new(HttpStatusCode.OK)
    {
        Content = new ByteArrayContent(bytes),
    };

    private static CogTestHttpHandler CreateRangeHandler(byte[] archive)
        => new(req => ServeRange(req, archive));

    private static Task<HttpResponseMessage> ServeRange(HttpRequestMessage req, byte[] archive)
    {
        if (req.Headers.Range is not { } range)
        {
            return Task.FromResult(ByteResponse(archive));
        }

        var r = range.Ranges.First();
        var from = (int)(r.From ?? 0);
        var to = (int)Math.Min(r.To ?? (archive.Length - 1), archive.Length - 1);
        var partial = new HttpResponseMessage(HttpStatusCode.PartialContent)
        {
            Content = new ByteArrayContent(archive[from..(to + 1)]),
        };
        partial.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, to, archive.Length);
        return Task.FromResult(partial);
    }

    private sealed record EdgeArchiveSpec(
        byte MinZoom,
        byte MaxZoom,
        int Z,
        int X,
        int Y,
        byte[] EncodedTile,
        PmTilesCompression TileCompression,
        string MetadataJson);

    private static byte[] BuildArchive(EdgeArchiveSpec spec)
    {
        var tileId = PmTilesBinaryCodec.XyzToTileId(spec.Z, spec.X, spec.Y);
        using var dir = new MemoryStream();
        WriteVarint(dir, 1);
        WriteVarint(dir, tileId);
        WriteVarint(dir, 1);
        WriteVarint(dir, (ulong)spec.EncodedTile.Length);
        WriteVarint(dir, 1);
        var rawDir = dir.ToArray();
        var rawMeta = Encoding.UTF8.GetBytes(spec.MetadataJson);

        var rootOffset = (ulong)PmTilesBinaryCodec.HeaderSize;
        var metaOffset = rootOffset + (ulong)rawDir.Length;
        var tileOffset = metaOffset + (ulong)rawMeta.Length;

        var header = new byte[PmTilesBinaryCodec.HeaderSize];
        "PMTiles"u8.CopyTo(header);
        header[7] = 3;
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(8), rootOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(16), (ulong)rawDir.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(24), metaOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(32), (ulong)rawMeta.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(56), tileOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(64), (ulong)spec.EncodedTile.Length);
        header[96] = 1;
        header[97] = (byte)PmTilesCompression.None;
        header[98] = (byte)spec.TileCompression;
        header[99] = (byte)PmTilesTileType.Mvt;
        header[100] = spec.MinZoom;
        header[101] = spec.MaxZoom;

        using var ms = new MemoryStream();
        ms.Write(header);
        ms.Write(rawDir);
        ms.Write(rawMeta);
        ms.Write(spec.EncodedTile);
        return ms.ToArray();
    }

    private static void WriteVarint(Stream stream, ulong value)
    {
        while (value >= 0x80)
        {
            stream.WriteByte((byte)((value & 0x7F) | 0x80));
            value >>= 7;
        }

        stream.WriteByte((byte)value);
    }

    private static byte[] GzipCompress(byte[] input)
    {
        using var ms = new MemoryStream();
        using (var gzip = new GZipStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(input);
        }

        return ms.ToArray();
    }

    private static byte[] BrotliCompress(byte[] input)
    {
        using var ms = new MemoryStream();
        using (var brotli = new BrotliStream(ms, CompressionLevel.Fastest, leaveOpen: true))
        {
            brotli.Write(input);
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
