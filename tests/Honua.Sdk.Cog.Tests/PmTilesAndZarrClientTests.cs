// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Cog.Extensions;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.PmTiles.Internal;
using Honua.Sdk.Cog.Zarr;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.Cog.Tests;

public sealed class PmTilesAndZarrClientTests
{
    [Fact]
    public async Task PmTiles_ReadsHeaderMetadataAndDecompressedTileViaRangeRequests()
    {
        var tilePayload = "vector-tile-bytes"u8.ToArray();
        var archive = BuildSyntheticPmTilesArchive(new SyntheticPmTilesSpec(1, 1, 0, tilePayload, "{\"name\":\"parcels\"}", PmTilesCompression.Gzip, PmTilesCompression.Gzip, PmTilesTileType.Mvt));
        var seenRanges = new List<string>();
        using var handler = CreateRangeHandler(archive, seenRanges);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://tiles.honua.test") };
        var client = new HonuaPmTilesClient(http);
        var url = new Uri("https://cdn.honua.test/maps/parcels.pmtiles");

        var header = await client.GetHeaderAsync(url);
        Assert.Equal(3, header.SpecVersion);
        Assert.Equal(PmTilesTileType.Mvt, header.TileType);
        Assert.Equal(-122.5, header.MinLongitude, 5);

        var metadata = await client.GetMetadataAsync(url);
        Assert.Equal("parcels", metadata.GetProperty("name").GetString());

        var tile = await client.GetTileAsync(url, new PmTilesTileRequest { Z = 1, X = 1, Y = 0 });
        Assert.NotNull(tile);
        Assert.True(tile.IsDecompressed);
        Assert.Equal("application/vnd.mapbox-vector-tile", tile.ContentType);
        Assert.Equal(tilePayload, tile.Data);
        Assert.Null(await client.GetTileAsync(url, new PmTilesTileRequest { Z = 1, X = 0, Y = 1 }));
        Assert.NotEmpty(seenRanges);
    }

    [Fact]
    public async Task PmTiles_ArtifactIdRoutesToManagedProxyEndpoint()
    {
        var tilePayload = new byte[] { 0x89, 0x50, 0x4E, 0x47 };
        var archive = BuildSyntheticPmTilesArchive(new SyntheticPmTilesSpec(0, 0, 0, tilePayload, "{}", PmTilesCompression.None, PmTilesCompression.None, PmTilesTileType.Png));
        string? capturedPath = null;
        using var handler = new DelegateHandler(req =>
        {
            capturedPath = req.RequestUri!.AbsolutePath;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(archive) });
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") };
        var tile = await new HonuaPmTilesClient(http).GetTileAsync("public/basemap.pmtiles", new PmTilesTileRequest { Z = 0, X = 0, Y = 0 });
        Assert.NotNull(tile);
        Assert.Equal("/api/v1/tiles/pmtiles/public/basemap.pmtiles", capturedPath);
        Assert.Equal("image/png", tile.ContentType);
        Assert.Equal(tilePayload, tile.Data);
    }

    [Fact]
    public async Task ZarrV3_ReadsMetadataAttributesAndDecompressedChunk()
    {
        var rawChunk = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        using var handler = CreateZarrV3Handler(GzipCompress(rawChunk));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://data.honua.test/store.zarr") };
        var client = new HonuaZarrClient(http);

        var meta = await client.GetMetadataAsync("temp");
        Assert.Equal(ZarrFormatVersion.V3, meta.Format);
        Assert.Equal([100L, 200L], meta.Shape);
        Assert.Equal([50, 50], meta.Chunks);
        Assert.Equal("gzip", meta.Compressor);

        var attrs = await client.GetAttributesAsync("temp");
        Assert.Equal("kelvin", attrs.GetProperty("units").GetString());

        var chunk = await client.ReadChunkAsync(new ZarrChunkRequest { ArrayPath = "temp", ChunkCoordinates = [0, 1], Metadata = meta });
        Assert.NotNull(chunk);
        Assert.True(chunk.IsDecompressed);
        Assert.Equal("c/0/1", chunk.ChunkKey);
        Assert.Equal(rawChunk, chunk.Data);
        Assert.Null(await client.ReadChunkAsync(new ZarrChunkRequest { ArrayPath = "temp", ChunkCoordinates = [9, 9], Metadata = meta }));
    }

    [Fact]
    public async Task ZarrV2_FallsBackToDotZarrayAndDotZattrsAndReadsChunk()
    {
        var chunkBytes = new byte[] { 10, 20, 30, 40 };
        using var handler = CreateZarrV2Handler(chunkBytes);
        using var http = new HttpClient(handler);
        var client = new HonuaZarrClient(http);
        var storeUri = new Uri("https://cdn.honua.test/elevation.zarr");

        var meta = await client.GetMetadataAsync(storeUri);
        Assert.Equal(ZarrFormatVersion.V2, meta.Format);
        Assert.Equal("<f4", meta.DataType);

        var attrs = await client.GetAttributesAsync(storeUri);
        Assert.Equal("EPSG:4326", attrs.GetProperty("crs").GetString());

        var chunk = await client.ReadChunkAsync(storeUri, new ZarrChunkRequest { ChunkCoordinates = [1, 0], Metadata = meta });
        Assert.NotNull(chunk);
        Assert.Equal("1.0", chunk.ChunkKey);
        Assert.Equal(chunkBytes, chunk.Data);
    }

    [Theory]
    [InlineData("../secret.pmtiles")]
    [InlineData("public/../secret.pmtiles")]
    [InlineData("./basemap.pmtiles")]
    [InlineData("public\\basemap.pmtiles")]
    public async Task PmTilesAndZarr_RejectPathTraversalSegments(string badPath)
    {
        using var handler = new DelegateHandler(_ => throw new InvalidOperationException("HTTP should not be invoked."));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.example.com") };

        await Assert.ThrowsAsync<ArgumentException>(() => new HonuaPmTilesClient(http).GetHeaderAsync(badPath));
        await Assert.ThrowsAsync<ArgumentException>(() => new HonuaZarrClient(http).GetMetadataAsync(badPath));
    }

    [Fact]
    public async Task Zarr_PreservesSignedUrlQueryStringWhenAppendingPaths()
    {
        Uri? capturedUri = null;
        using var handler = new DelegateHandler(req =>
        {
            capturedUri = req.RequestUri;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"zarr_format":3,"node_type":"group"}""", Encoding.UTF8, "application/json"),
            });
        });

        using var http = new HttpClient(handler);
        var client = new HonuaZarrClient(http);
        await client.GetMetadataAsync(new Uri("https://storage.honua.test/store.zarr?sig=abc123"), "temp");
        Assert.Equal("https://storage.honua.test/store.zarr/temp/zarr.json?sig=abc123", capturedUri!.AbsoluteUri);
    }

    [Fact]
    public void DiRegistration_AddHonuaPmTilesAndAddHonuaZarr_ResolveClientsAndValidateOptions()
    {
        var services = new ServiceCollection();
        services.AddHonuaPmTiles(o => o.BaseAddress = new Uri("https://honua.example.com"));
        services.AddHonuaZarr(o => o.BaseAddress = new Uri("https://honua.example.com"));

        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<IHonuaPmTilesClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaZarrClient>());

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaPmTiles(o => o.MaxTileBytes = 0));
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaZarr(o => o.MaxChunkBytes = -1));
    }

    private static DelegateHandler CreateRangeHandler(byte[] archive, List<string> seenRanges) => new(req =>
    {
        if (req.Headers.Range is not { } range)
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(archive) });
        }

        seenRanges.Add(range.ToString());
        var r = range.Ranges.First();
        var from = (int)(r.From ?? 0);
        var to = (int)Math.Min(r.To ?? (archive.Length - 1), archive.Length - 1);
        var partial = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(archive[from..(to + 1)]) };
        partial.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, to, archive.Length);
        return Task.FromResult(partial);
    });

    private static DelegateHandler CreateZarrV3Handler(byte[] gzippedChunk) => new(req =>
    {
        const string zarrJson = """
            {"zarr_format":3,"node_type":"array","shape":[100,200],"data_type":"float32",
             "chunk_grid":{"name":"regular","configuration":{"chunk_shape":[50,50]}},
             "chunk_key_encoding":{"name":"default","configuration":{"separator":"/"}},
             "codecs":[{"name":"bytes"},{"name":"gzip"}],"dimension_names":["y","x"],"attributes":{"units":"kelvin"}}
            """;
        var path = req.RequestUri!.AbsolutePath;
        if (path.EndsWith("/temp/zarr.json", StringComparison.Ordinal))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(zarrJson, Encoding.UTF8, "application/json") });
        }

        if (path.EndsWith("/temp/c/0/1", StringComparison.Ordinal))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(gzippedChunk) });
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    });

    private static DelegateHandler CreateZarrV2Handler(byte[] chunkBytes) => new(req =>
    {
        const string zarray = """{"zarr_format":2,"shape":[64,64],"chunks":[32,32],"dtype":"<f4","order":"C","dimension_separator":".","compressor":null,"fill_value":0.0}""";
        var path = req.RequestUri!.AbsolutePath;
        if (path.EndsWith("/.zarray", StringComparison.Ordinal))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(zarray, Encoding.UTF8, "application/json") });
        }

        if (path.EndsWith("/.zattrs", StringComparison.Ordinal))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"crs\":\"EPSG:4326\"}", Encoding.UTF8, "application/json") });
        }

        if (path.EndsWith("/1.0", StringComparison.Ordinal))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(chunkBytes) });
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    });

    private static byte[] BuildSyntheticPmTilesArchive(SyntheticPmTilesSpec spec)
    {
        var tileId = PmTilesBinaryCodec.XyzToTileId(spec.Z, spec.X, spec.Y);
        var encodedTile = spec.TileCompression == PmTilesCompression.Gzip ? GzipCompress(spec.TilePayload) : spec.TilePayload;
        var rawDir = BuildSingleEntryDirectory(tileId, (ulong)encodedTile.Length);
        var encodedDir = spec.InternalCompression == PmTilesCompression.Gzip ? GzipCompress(rawDir) : rawDir;
        var rawMeta = Encoding.UTF8.GetBytes(spec.MetadataJson);
        var encodedMeta = spec.InternalCompression == PmTilesCompression.Gzip ? GzipCompress(rawMeta) : rawMeta;

        var header = BuildPmTilesHeader(spec, (ulong)encodedDir.Length, (ulong)encodedMeta.Length, (ulong)encodedTile.Length);
        using var archive = new MemoryStream();
        archive.Write(header);
        archive.Write(encodedDir);
        archive.Write(encodedMeta);
        archive.Write(encodedTile);
        return archive.ToArray();
    }

    private static byte[] BuildSingleEntryDirectory(ulong tileId, ulong length)
    {
        using var dir = new MemoryStream();
        WriteVarint(dir, 1);
        WriteVarint(dir, tileId);
        WriteVarint(dir, 1);
        WriteVarint(dir, length);
        WriteVarint(dir, 1);
        return dir.ToArray();
    }

    private static byte[] BuildPmTilesHeader(SyntheticPmTilesSpec spec, ulong dirLen, ulong metaLen, ulong tileLen)
    {
        var rootOffset = (ulong)PmTilesBinaryCodec.HeaderSize;
        var metaOffset = rootOffset + dirLen;
        var tileOffset = metaOffset + metaLen;
        var header = new byte[PmTilesBinaryCodec.HeaderSize];
        "PMTiles"u8.CopyTo(header);
        header[7] = 3;
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(8), rootOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(16), dirLen);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(24), metaOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(32), metaLen);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(56), tileOffset);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(64), tileLen);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(72), 1);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(80), 1);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(88), 1);
        header[96] = 1;
        header[97] = (byte)spec.InternalCompression;
        header[98] = (byte)spec.TileCompression;
        header[99] = (byte)spec.TileType;
        header[101] = 4;
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(102), -1_225_000_000);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(106), 377_000_000);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(110), -1_220_000_000);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(114), 380_000_000);
        return header;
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

    private sealed record SyntheticPmTilesSpec(
        int Z,
        int X,
        int Y,
        byte[] TilePayload,
        string MetadataJson,
        PmTilesCompression InternalCompression,
        PmTilesCompression TileCompression,
        PmTilesTileType TileType);

    private sealed class DelegateHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request);
    }
}
