---
type: guide
title: "Read PMTiles, Zarr, FlatGeobuf, and GeoParquet"
description: "Stream PMTiles v3 archives and Zarr v2/v3 multidimensional arrays over HTTP, and decode FlatGeobuf and GeoParquet payloads into NetTopologySuite features."
tags: [cloud-native, pmtiles, zarr, flatgeobuf, geoparquet]
---
# Cloud-Native Geospatial Formats

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes.

Honua provides pure .NET, NativeAOT- and trim-safe readers for cloud-native tile, multidimensional
array, and vector file formats across two packages:

- `Honua.Sdk.Cog`: `HonuaPmTilesClient` (`IHonuaPmTilesClient`) for PMTiles v3 archives,
  `HonuaZarrClient` (`IHonuaZarrClient`) for Zarr v2 and v3 stores, and `IHonuaCogClient` for
  Cloud-Optimized GeoTIFF tiles.
- `Honua.Sdk.Geometry`: `FlatGeobufVectorPayloadReader` and `GeoParquetVectorPayloadReader`
  (also accessible through `VectorPayloadReaders.ForFormat` / `VectorPayloadReaders.ReadAsync`) for
  decoding vector files into `NetTopologySuite` geometries and typed attributes.

## Install and Register

```bash
dotnet add package Honua.Sdk.Cog
dotnet add package Honua.Sdk.Geometry
```

```csharp
using Honua.Sdk.Cog.Extensions;

builder.Services.AddHonuaPmTiles(options =>
{
    options.BaseAddress = new Uri("https://your-honua-server.example");
    options.ApiKey = apiKey;
});

builder.Services.AddHonuaZarr(options =>
{
    options.BaseAddress = new Uri("https://your-honua-server.example/data/store.zarr");
});
```

## PMTiles v3 Archives (`HonuaPmTilesClient`)

`IHonuaPmTilesClient` fetches only the needed HTTP byte ranges from direct archive URLs (public CDN
objects or short-lived signed URLs) or from Honua managed artifact IDs
(`/api/v1/tiles/pmtiles/{artifactId}`). Gzip-compressed directory entries and tiles are decompressed
transparently.

```csharp
using Honua.Sdk.Cog.PmTiles;

var archiveUrl = new Uri("https://cdn.your-honua-server.example/maps/parcels.pmtiles");

var header = await pmTilesClient.GetHeaderAsync(archiveUrl, cancellationToken);
var metadata = await pmTilesClient.GetMetadataAsync(archiveUrl, cancellationToken);
var tile = await pmTilesClient.GetTileAsync(
    archiveUrl,
    new PmTilesTileRequest { Z = 10, X = 163, Y = 395 },
    cancellationToken);

if (tile is not null)
{
    Console.WriteLine($"Tile {tile.ContentType}: {tile.Data.Length} bytes (decompressed={tile.IsDecompressed})");
}
```

Pass a managed artifact ID string (for example `"public/basemap.pmtiles"`) instead of a `Uri` to
read through the authenticated Honua proxy endpoint. Path traversal segments (`..`, `.`, `\`) are
rejected before any HTTP request is issued.

The client keeps the header and root directory of up to `MaxCachedArchives` archives (64 by default)
and checks every response against the `ETag` or `Last-Modified` value they came with. When an archive
is replaced at the same URL, the next call reads the new archive. If it keeps changing during a call,
the call throws `HonuaCogException` with the error code `asset-changed`. Archives served without either
header are read afresh on each call, so serve them with an `ETag`.

## Zarr v2 and v3 Stores (`HonuaZarrClient`)

`IHonuaZarrClient` inspects Zarr v3 (`zarr.json`) metadata first and falls back automatically to
Zarr v2 (`.zarray` / `.zgroup` and `.zattrs`). Query strings on signed object-storage URLs are
preserved when resolving sub-paths and chunk keys.

```csharp
using Honua.Sdk.Cog.Zarr;

var storeUrl = new Uri("https://cdn.your-honua-server.example/weather.zarr");

var metadata = await zarrClient.GetMetadataAsync(storeUrl, arrayPath: "temperature", cancellationToken);
var attributes = await zarrClient.GetAttributesAsync(storeUrl, arrayPath: "temperature", cancellationToken);
var chunk = await zarrClient.ReadChunkAsync(
    storeUrl,
    new ZarrChunkRequest
    {
        ArrayPath = "temperature",
        ChunkCoordinates = [0, 1],
        Metadata = metadata,
    },
    cancellationToken);

if (chunk is not null)
{
    Console.WriteLine($"Chunk {chunk.ChunkKey}: {chunk.Data.Length} bytes (format={metadata.Format})");
}
```

Missing chunks return `null` instead of throwing, matching standard sparse Zarr store semantics. A coordinate
with more or fewer indexes than the array has dimensions throws `ArgumentException`.

Object storage answers `403` for a missing key when the caller may not list the bucket. Set
`HonuaZarrClientOptions.TreatForbiddenAsMissing` to read such a `403` as a missing chunk or document.

`ReadChunkAsync` undoes `gzip`, `zlib`, `zstd` and `crc32c`, and returns the elements in the data type and order
that the metadata declares (`metadata.DataType`, `metadata.Order`). Zarr v3 elements are little-endian. A chunk that
needs anything else, such as `blosc`, a v2 filter, a changed axis order, big-endian v3 data or sharding, throws
`HonuaCogException` with the error code `ZARR_CODEC_UNSUPPORTED` and the name of the codec. `zstd` is refused in a
browser. A chunk that decodes to a size other than its shape and data type need throws the error code
`ZARR_DATA_INVALID`, and so does an array with a storage transformer or an unknown chunk key encoding. The size is
not checked when the client does not know the data type. Set `ZarrChunkRequest.Decompress = false` to get the stored
bytes of a chunk and decode them yourself.

## FlatGeobuf (`FlatGeobufVectorPayloadReader`)

`FlatGeobufVectorPayloadReader` parses FlatGeobuf v3 headers, skips optional Hilbert R-tree spatial
indexes automatically, and decodes features into `VectorPayloadFeature` instances with
`NetTopologySuite` geometries and `JsonElement` attribute values.

```csharp
using Honua.Sdk.Geometry.Vector;

await using var headerStream = File.OpenRead("parks.fgb");
var header = await FlatGeobufVectorPayloadReader.ReadHeaderAsync(headerStream, cancellationToken);
Console.WriteLine($"{header.Name}: {header.FeaturesCount} features ({header.Crs})");

await using var featureStream = File.OpenRead("parks.fgb");
await foreach (var feature in FlatGeobufVectorPayloadReader.ReadStreamingAsync(featureStream, cancellationToken: cancellationToken))
{
    Console.WriteLine($"{feature.Geometry?.GeometryType}: {feature.Attributes["name"].GetString()}");
}
```

A file that ends before the number of features in its header throws `InvalidDataException`.

To materialize an entire feature set using the unified format dispatcher:

```csharp
await using var stream = File.OpenRead("parks.fgb");
var featureSet = await VectorPayloadReaders.ReadAsync(stream, VectorPayloadFormat.FlatGeobuf, cancellationToken: cancellationToken);
```

## GeoParquet (`GeoParquetVectorPayloadReader`)

`GeoParquetVectorPayloadReader` reads GeoParquet footer metadata (`geo` JSON key, primary geometry
column, CRS, and bounding boxes) and decodes uncompressed, gzip and Zstandard WKB geometry
columns and attribute columns without reflection. In a browser it does not decode Zstandard.

```csharp
using Honua.Sdk.Geometry.Vector;

await using var metaStream = File.OpenRead("cities.parquet");
var metadata = await GeoParquetVectorPayloadReader.ReadMetadataAsync(metaStream, cancellationToken);
Console.WriteLine($"GeoParquet {metadata.Geo?.Version}: {metadata.RowCount} rows, primary={metadata.Geo?.PrimaryColumn}");

await using var dataStream = File.OpenRead("cities.parquet");
var featureSet = await VectorPayloadReaders.ReadAsync(dataStream, VectorPayloadFormat.GeoParquet, cancellationToken: cancellationToken);
foreach (var feature in featureSet.Features)
{
    Console.WriteLine($"{feature.Geometry?.ToText()} -> {feature.Attributes["city"].GetString()}");
}
```

Date columns are returned as ISO 8601 text such as `2024-02-29`. Timestamp columns are
returned as `2024-02-29T12:30:45.25Z`, or without the `Z` when the column holds local time.
The older INT96 timestamps have no zone in the file, so they have no `Z` either. Columns with a time of day are
returned as `12:30:45.25`, and `Where` compares them with 24-hour text such as `'09:00'`,
to 100 nanoseconds.

Text, enum and JSON columns are returned as text. Other binary columns are returned as base64.

Decimal columns are returned as JSON numbers with every digit of the file. `JsonElement.GetDecimal` rounds a
number with more digits than `decimal` holds and throws when the number is out of its range. `GetRawText` returns
the digits as they are.

A file without a `crs` entry holds longitude and latitude, and its geometries have the SRID 4326. When the file says
that its CRS is undefined, or defines one without an authority code, the geometries have the SRID 0. `Crs` of the
feature set then holds the name from the definition, if there is one, and `RawCrs` of the column metadata holds the
whole definition. The CRS of the file applies to every geometry. An SRID inside a geometry counts only when the file
leaves its CRS undefined.

If a GeoParquet file uses a compression codec that the reader does not support (such as Snappy), `ReadMetadataAsync` still succeeds while `ReadAsync` throws an actionable
`NotSupportedException` naming the codec.

Pages in every standard encoding are read: plain, dictionary, run-length, delta and
byte-stream-split. A file with a list column, or with a geometry column that is not WKB,
throws `NotSupportedException`. A page that is cut short or that names an entry its dictionary does not hold throws
`InvalidDataException`.

An extent that crosses the antimeridian continues past the end of the world, past 180 degrees or past the matching
easting of Web Mercator, World Mercator or Plate Carrée. In another projected CRS an extent whose west edge is east of
its east edge is returned as null.

## Select rows from a file

Every vector reader applies `VectorPayloadReadOptions.Query` while it reads:

```csharp
using NetTopologySuite.Geometries;

await using var parks = File.OpenRead("parks.parquet");
var largeParks = await VectorPayloadReaders.ReadAsync(
    parks,
    VectorPayloadFormat.GeoParquet,
    new VectorPayloadReadOptions
    {
        Query = new VectorPayloadQuery
        {
            Where = "category = 'park' AND area > 5",
            Bounds = new Envelope(-158.3, -157.6, 21.2, 21.8),
            TimeField = "opened_at",
            TimeFrom = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
            OrderBy = "area DESC, name",
            Limit = 100,
        },
    },
    cancellationToken);
```

`Where` takes the comparisons, `IN`, `BETWEEN`, `LIKE`, `IS NULL`, `AND`, `OR` and `NOT` of SQL, on
columns and literal values. Large integers and decimals are compared exactly. The exception is a GeoParquet
decimal column declared with more than 28 digits: a query on it throws `NotSupportedException`. GeoParquet and
FlatGeobuf declare which columns hold times, and those are compared as times, to 100 nanoseconds. GeoServices JSON
holds times as milliseconds since 1970, which compare as numbers and cannot be used as `TimeField`. Other formats hold times as text. A time without a zone counts as UTC. A nested
GeoParquet column has the name of its group in front, as in `bbox.xmin`. A condition that cannot be
applied, such as one that names an unknown column or calls a function, throws `ArgumentException`.
`Bounds` uses the coordinate system of the file, and both times are inclusive.
`FlatGeobufVectorPayloadReader.ReadStreamingAsync` applies the same query except `OrderBy`.

## Runnable Sample

See all four cloud-native readers running end-to-end with synthetic in-memory fixtures in
[examples/Wave25GeospatialShowcase](https://github.com/honua-io/honua-sdk-dotnet/tree/trunk/examples/Wave25GeospatialShowcase):

```bash
dotnet run --project examples/Wave25GeospatialShowcase/Wave25GeospatialShowcase.csproj
```
