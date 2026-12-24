// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.Geometry.Vector;

namespace Wave25GeospatialShowcase;

internal static class CloudNativeSection
{
    public static async Task<int> RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        await RunPmTilesAsync(output, cancellationToken);
        await RunZarrAsync(output, cancellationToken);

        var fgbCount = await ReadFlatGeobufAsync(output, cancellationToken);
        var parquetCount = await ReadGeoParquetAsync(output, cancellationToken);
        return fgbCount + parquetCount;
    }

    private static async Task RunPmTilesAsync(TextWriter output, CancellationToken cancellationToken)
    {
        var archive = BuildSingleTilePmTiles("mvt-tile-bytes"u8.ToArray(), """{"name":"parcels"}""");
        using var http = InProcessMockHandler.CreateClient(req => ServeByteRange(req, archive));
        IHonuaPmTilesClient client = new HonuaPmTilesClient(http);
        var url = new Uri("https://cdn.honua.example/maps/parcels.pmtiles");

        var header = await client.GetHeaderAsync(url, cancellationToken);
        var metadata = await client.GetMetadataAsync(url, cancellationToken);
        var tile = await client.GetTileAsync(url, new PmTilesTileRequest { Z = 0, X = 0, Y = 0 }, cancellationToken);

        await output.WriteLineAsync(
            $"[Cloud-Native] PMTiles v{header.SpecVersion} name={metadata.GetProperty("name").GetString()} tileBytes={tile?.Data.Length}",
            cancellationToken);
    }

    private static async Task RunZarrAsync(TextWriter output, CancellationToken cancellationToken)
    {
        var gzippedChunk = InProcessMockHandler.GzipCompress(new byte[50 * 50 * sizeof(float)]);
        using var http = InProcessMockHandler.CreateClient(req => RouteZarrRequest(req, gzippedChunk));
        IHonuaZarrClient client = new HonuaZarrClient(http);
        var storeUrl = new Uri("https://cdn.honua.example/weather.zarr");

        var metadata = await client.GetMetadataAsync(storeUrl, "temperature", cancellationToken);
        var attributes = await client.GetAttributesAsync(storeUrl, "temperature", cancellationToken);
        var chunk = await client.ReadChunkAsync(
            storeUrl,
            new ZarrChunkRequest { ArrayPath = "temperature", ChunkCoordinates = [0, 1], Metadata = metadata },
            cancellationToken);

        await output.WriteLineAsync(
            $"[Cloud-Native] Zarr {metadata.Format} units={attributes.GetProperty("units").GetString()} chunk={chunk?.ChunkKey} bytes={chunk?.Data.Length}",
            cancellationToken);
    }

    private static async Task<int> ReadFlatGeobufAsync(TextWriter output, CancellationToken cancellationToken)
    {
        await using var headerStream = OpenEmbeddedFixture("parks.fgb");
        var header = await FlatGeobufVectorPayloadReader.ReadHeaderAsync(headerStream, cancellationToken);

        await using var featureStream = OpenEmbeddedFixture("parks.fgb");
        var featureSet = await VectorPayloadReaders.ReadAsync(featureStream, VectorPayloadFormat.FlatGeobuf, cancellationToken: cancellationToken);
        var name = featureSet.Features[0].Attributes["name"].GetString();

        await output.WriteLineAsync(
            $"[Cloud-Native] FlatGeobuf layer={header.Name} crs={header.Crs} features={featureSet.Features.Count} first={name}",
            cancellationToken);

        return featureSet.Features.Count;
    }

    private static async Task<int> ReadGeoParquetAsync(TextWriter output, CancellationToken cancellationToken)
    {
        await using var metaStream = OpenEmbeddedFixture("cities.parquet");
        var metadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(metaStream, cancellationToken);

        await using var dataStream = OpenEmbeddedFixture("cities.parquet");
        var featureSet = await VectorPayloadReaders.ReadAsync(dataStream, VectorPayloadFormat.GeoParquet, cancellationToken: cancellationToken);
        var city = featureSet.Features[0].Attributes["city"].GetString();

        await output.WriteLineAsync(
            $"[Cloud-Native] GeoParquet v{metadata.Geo?.Version} rows={metadata.RowCount} features={featureSet.Features.Count} first={city}",
            cancellationToken);

        return featureSet.Features.Count;
    }

    private static Stream OpenEmbeddedFixture(string fileName)
        => typeof(CloudNativeSection).Assembly.GetManifestResourceStream($"Wave25GeospatialShowcase.fixtures.{fileName}")
            ?? throw new InvalidOperationException($"Missing embedded fixture '{fileName}'.");

    private static HttpResponseMessage ServeByteRange(HttpRequestMessage request, byte[] archive)
    {
        if (request.Headers.Range is not { } range)
        {
            return InProcessMockHandler.Binary(archive, "application/octet-stream");
        }

        var span = range.Ranges.First();
        var from = (int)(span.From ?? 0);
        var to = (int)Math.Min(span.To ?? (archive.Length - 1), archive.Length - 1);
        var partial = new HttpResponseMessage(HttpStatusCode.PartialContent)
        {
            Content = new ByteArrayContent(archive[from..(to + 1)]),
        };
        partial.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, to, archive.Length);
        return partial;
    }

    private static HttpResponseMessage RouteZarrRequest(HttpRequestMessage request, byte[] gzippedChunk)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/temperature/zarr.json", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Json("""
                {"zarr_format":3,"node_type":"array","shape":[100,200],"data_type":"float32",
                 "chunk_grid":{"name":"regular","configuration":{"chunk_shape":[50,50]}},
                 "chunk_key_encoding":{"name":"default","configuration":{"separator":"/"}},
                 "codecs":[{"name":"bytes"},{"name":"gzip"}],"dimension_names":["y","x"],"attributes":{"units":"kelvin"}}
                """);
        }

        if (path.EndsWith("/temperature/c/0/1", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Binary(gzippedChunk, "application/octet-stream");
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static byte[] BuildSingleTilePmTiles(byte[] tilePayload, string metadataJson)
    {
        const int headerSize = 127;
        byte[] dir = [1, 0, 1, (byte)tilePayload.Length, 1];
        var meta = Encoding.UTF8.GetBytes(metadataJson);
        var header = new byte[headerSize];
        "PMTiles"u8.CopyTo(header);
        header[7] = 3;
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(8), headerSize);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(16), (ulong)dir.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(24), (ulong)(headerSize + dir.Length));
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(32), (ulong)meta.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(56), (ulong)(headerSize + dir.Length + meta.Length));
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(64), (ulong)tilePayload.Length);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(72), 1);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(80), 1);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(88), 1);
        header[96] = 1;
        header[97] = (byte)PmTilesCompression.None;
        header[98] = (byte)PmTilesCompression.None;
        header[99] = (byte)PmTilesTileType.Mvt;

        using var archive = new MemoryStream();
        archive.Write(header);
        archive.Write(dir);
        archive.Write(meta);
        archive.Write(tilePayload);
        return archive.ToArray();
    }
}
