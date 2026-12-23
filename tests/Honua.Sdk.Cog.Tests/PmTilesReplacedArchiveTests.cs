// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.PmTiles.Internal;
using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class PmTilesReplacedArchiveTests
{
    private static readonly Uri ArchiveUri = new("https://assets.example.com/basemap.pmtiles");
    private static readonly PmTilesTileRequest WorldTile = new() { Z = 0, X = 0, Y = 0 };
    private static readonly PmTilesTileRequest DetailTile = new() { Z = 1, X = 1, Y = 0 };

    [Theory]
    [InlineData("\"first\"", "\"second\"")]
    [InlineData(null, null)]
    public async Task GetTileAsync_ArchiveIsReplaced_ReturnsTheNewTile(string? firstTag, string? secondTag)
    {
        var server = new ArchiveServer(SyntheticPmTiles.Build(0, WorldTile, "old"u8), firstTag);
        using var http = new HttpClient(server);
        var client = new HonuaPmTilesClient(http);
        await client.GetTileAsync(ArchiveUri, WorldTile);

        server.Publish(SyntheticPmTiles.Build(0, WorldTile, "new tile"u8), secondTag);
        var tile = await client.GetTileAsync(ArchiveUri, WorldTile);

        Assert.Equal("new tile"u8, tile!.Data);
    }

    [Theory]
    [InlineData(null, "\"second\"")]
    [InlineData("\"first\"", null)]
    public async Task GetTileAsync_ValidatorAppearsOrDisappearsWithAReplacementDuringTheRead_ReturnsOneVersion(string? firstTag, string? secondTag)
    {
        var server = new ArchiveServer(SyntheticPmTiles.Build(0, WorldTile, "old"u8), firstTag);
        server.BeforeEachRequest = () =>
        {
            if (server.RequestCount == 2)
            {
                server.Publish(SyntheticPmTiles.Build(0, WorldTile, "new"u8), secondTag);
            }
        };
        using var http = new HttpClient(server);

        var tile = await new HonuaPmTilesClient(http).GetTileAsync(ArchiveUri, WorldTile);

        Assert.Equal("new"u8, tile!.Data);
        Assert.Equal(4, server.RequestCount);
    }

    [Fact]
    public async Task GetTileAsync_TileWasAbsentBeforeTheReplacement_ReturnsTheNewTile()
    {
        var server = new ArchiveServer(SyntheticPmTiles.Build(0, WorldTile, "old"u8), "\"first\"");
        using var http = new HttpClient(server);
        var client = new HonuaPmTilesClient(http);
        Assert.Null(await client.GetTileAsync(ArchiveUri, DetailTile));

        server.Publish(SyntheticPmTiles.Build(1, DetailTile, "new tile"u8), "\"second\"");
        var tile = await client.GetTileAsync(ArchiveUri, DetailTile);

        Assert.Equal("new tile"u8, tile!.Data);
    }

    [Fact]
    public async Task GetHeaderAsync_ArchiveIsReplaced_ReturnsTheNewHeader()
    {
        var server = new ArchiveServer(SyntheticPmTiles.Build(0, WorldTile, "old"u8), "\"first\"");
        using var http = new HttpClient(server);
        var client = new HonuaPmTilesClient(http);
        await client.GetHeaderAsync(ArchiveUri);

        server.Publish(SyntheticPmTiles.Build(1, DetailTile, "new tile"u8), "\"second\"");
        var header = await client.GetHeaderAsync(ArchiveUri);

        Assert.Equal(1, header.MaxZoom);
    }

    [Fact]
    public async Task GetTileAsync_NewArchiveEndsBeforeTheOldTile_ReturnsTheNewTile()
    {
        var longMetadata = $$"""{"attribution":"{{new string('x', 500)}}"}""";
        var server = new ArchiveServer(SyntheticPmTiles.Build(0, WorldTile, "old"u8, longMetadata), "\"first\"");
        using var http = new HttpClient(server);
        var client = new HonuaPmTilesClient(http);
        await client.GetTileAsync(ArchiveUri, WorldTile);

        server.Publish(SyntheticPmTiles.Build(0, WorldTile, "new tile"u8), "\"second\"");
        var tile = await client.GetTileAsync(ArchiveUri, WorldTile);

        Assert.Equal("new tile"u8, tile!.Data);
    }

    [Fact]
    public async Task GetTileAsync_ArchiveChangesOnEveryRequest_ThrowsAssetChanged()
    {
        var revision = 0;
        var server = new ArchiveServer(SyntheticPmTiles.Build(0, WorldTile, "tile"u8), "\"0\"");
        server.BeforeEachRequest = () => server.EntityTag = $"\"{++revision}\"";
        using var http = new HttpClient(server);

        var error = await Assert.ThrowsAsync<HonuaCogException>(
            () => new HonuaPmTilesClient(http).GetTileAsync(ArchiveUri, WorldTile));

        Assert.Equal("asset-changed", error.ErrorCode);
        Assert.Equal(6, server.RequestCount);
    }

    [Fact]
    public async Task GetTileAsync_ArchiveIsUnchanged_ReadsItsDirectoryOnce()
    {
        var server = new ArchiveServer(SyntheticPmTiles.Build(0, WorldTile, "tile"u8), "\"only\"");
        using var http = new HttpClient(server);
        var client = new HonuaPmTilesClient(http);

        await client.GetTileAsync(ArchiveUri, WorldTile);
        await client.GetTileAsync(ArchiveUri, WorldTile);

        Assert.Equal(3, server.RequestCount);
    }

    [Fact]
    public async Task GetHeaderAsync_ServerIgnoresRangesOfALargeArchive_ReadsTheCachedHeader()
    {
        var archive = SyntheticPmTiles.Build(0, WorldTile, new byte[50_000]);
        using var http = new HttpClient(new CogTestHttpHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(archive),
            Headers = { ETag = EntityTagHeaderValue.Parse("\"only\"") },
        })));
        var client = new HonuaPmTilesClient(http);

        var first = await client.GetHeaderAsync(ArchiveUri);

        Assert.Equal(first, await client.GetHeaderAsync(ArchiveUri));
    }

    [Fact]
    public async Task GetMetadataAsync_SectionLiesOutsideAnyArchive_FailsAsAnUnreadableArchive()
    {
        var archive = SyntheticPmTiles.Build(0, WorldTile, "tile"u8);
        BinaryPrimitives.WriteUInt64LittleEndian(archive.AsSpan(24), ulong.MaxValue);
        BinaryPrimitives.WriteUInt64LittleEndian(archive.AsSpan(32), 2);
        using var http = new HttpClient(new ArchiveServer(archive, "\"v1\""));

        var unreadable = await Assert.ThrowsAsync<HonuaCogException>(() => new HonuaPmTilesClient(http).GetMetadataAsync(ArchiveUri));

        Assert.Equal("PMTILES_ARCHIVE_INVALID", unreadable.ErrorCode);
        Assert.Equal(HonuaFailureKind.InvalidResponse, unreadable.FailureKind);
    }

    [Fact]
    public async Task GetTileAsync_CachedArchiveWasCorrupt_ReadsTheRepairedArchive()
    {
        var corrupt = SyntheticPmTiles.Build(0, WorldTile, "tile"u8);
        corrupt.AsSpan(PmTilesBinaryCodec.HeaderSize, 5).Fill(0xFF);
        var server = new ArchiveServer(corrupt, "\"corrupt\"");
        using var http = new HttpClient(server);
        var client = new HonuaPmTilesClient(http);
        var unreadable = await Assert.ThrowsAsync<HonuaCogException>(() => client.GetTileAsync(ArchiveUri, WorldTile));
        Assert.Equal("PMTILES_ARCHIVE_INVALID", unreadable.ErrorCode);

        server.Publish(SyntheticPmTiles.Build(0, WorldTile, "repaired"u8), "\"repaired\"");
        var tile = await client.GetTileAsync(ArchiveUri, WorldTile);

        Assert.Equal("repaired"u8, tile!.Data);
    }

    [Theory]
    [InlineData(1, 6)]
    [InlineData(2, 5)]
    public async Task GetTileAsync_MoreArchivesThanTheCacheHolds_ReadsDroppedHeadersAgain(int maxCachedArchives, int requestCount)
    {
        var server = new ArchiveServer(SyntheticPmTiles.Build(0, WorldTile, "tile"u8), "\"only\"");
        using var http = new HttpClient(server);
        var client = new HonuaPmTilesClient(http, new HonuaPmTilesClientOptions { MaxCachedArchives = maxCachedArchives });

        await client.GetTileAsync(ArchiveUri, WorldTile);
        await client.GetTileAsync(new Uri(ArchiveUri, "other.pmtiles"), WorldTile);
        await client.GetTileAsync(ArchiveUri, WorldTile);

        Assert.Equal(requestCount, server.RequestCount);
    }

    [Fact]
    public async Task GetTileAsync_CacheIsFull_DropsTheLeastRecentlyUsedArchive()
    {
        var server = new ArchiveServer(SyntheticPmTiles.Build(0, WorldTile, "tile"u8), "\"only\"");
        using var http = new HttpClient(server);
        var client = new HonuaPmTilesClient(http, new HonuaPmTilesClientOptions { MaxCachedArchives = 2 });
        await client.GetTileAsync(ArchiveUri, WorldTile);
        await client.GetTileAsync(new Uri(ArchiveUri, "second.pmtiles"), WorldTile);
        await client.GetTileAsync(ArchiveUri, WorldTile);
        await client.GetTileAsync(new Uri(ArchiveUri, "third.pmtiles"), WorldTile);
        var requestsBefore = server.RequestCount;

        await client.GetTileAsync(ArchiveUri, WorldTile);

        Assert.Equal(1, server.RequestCount - requestsBefore);
    }

    [Fact]
    public void Constructor_CacheHoldsNoArchive_Throws()
    {
        using var http = new HttpClient();

        Assert.Throws<HonuaConfigurationException>(
            () => new HonuaPmTilesClient(http, new HonuaPmTilesClientOptions { MaxCachedArchives = 0 }));
    }

    private sealed class ArchiveServer(byte[] archive, string? entityTag) : HttpMessageHandler
    {
        private byte[] _archive = archive;

        public string? EntityTag { get; set; } = entityTag;

        public Action? BeforeEachRequest { get; set; }

        public int RequestCount { get; private set; }

        public void Publish(byte[] archive, string? entityTag)
        {
            _archive = archive;
            EntityTag = entityTag;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestCount++;
            BeforeEachRequest?.Invoke();
            var range = request.Headers.Range!.Ranges.Single();
            var from = (int)range.From!.Value;
            if (from >= _archive.Length)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable));
            }

            var to = (int)Math.Min(range.To!.Value, _archive.Length - 1);
            var response = new HttpResponseMessage(HttpStatusCode.PartialContent)
            {
                Content = new ByteArrayContent(_archive[from..(to + 1)]),
            };
            response.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, to, _archive.Length);
            response.Headers.ETag = EntityTag is null ? null : EntityTagHeaderValue.Parse(EntityTag);
            return Task.FromResult(response);
        }
    }
}
