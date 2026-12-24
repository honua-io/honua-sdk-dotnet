// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Vector;

/// <summary>
/// Options used by vector payload readers.
/// </summary>
public sealed record VectorPayloadReadOptions
{
    /// <summary>Optional geometry factory used by JSON and GML readers.</summary>
    public GeometryFactory? GeometryFactory { get; init; }

    /// <summary>Rows to return and their order; null returns every row as stored.</summary>
    public VectorPayloadQuery? Query { get; init; }

    /// <summary>Position of the first returned feature in the whole result, used to detect further pages.</summary>
    public long? StartIndex { get; init; }

    /// <summary>CRS that the server used for GeoJSON coordinates; a URN or URI keeps the axis order of its authority, so latitude or northing can come first.</summary>
    public string? CoordinateCrs { get; init; }

    /// <summary>Largest GeoParquet payload to read, 64 MiB by default. A higher limit also allows a decompressed page larger than 64 MiB.</summary>
    public long MaxPayloadBytes
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            field = value;
        }
    } = GeoParquetVectorPayloadReader.DefaultMaxPayloadBytes;
}
