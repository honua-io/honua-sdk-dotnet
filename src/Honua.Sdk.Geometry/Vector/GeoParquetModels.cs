// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using NetTopologySuite.Geometries;

using Honua.Sdk.Geometry.Vector.Internal;

namespace Honua.Sdk.Geometry.Vector;

/// <summary>Schema column entry extracted from a Parquet file footer.</summary>
public sealed record ParquetSchemaColumn
{
    /// <summary>Column name in the Parquet schema.</summary>
    public required string Name { get; init; }

    /// <summary>Parquet physical type name (for example <c>BYTE_ARRAY</c>, <c>INT64</c>, <c>DOUBLE</c>).</summary>
    public required string PhysicalType { get; init; }

    /// <summary>Optional Parquet converted/logical type name (for example <c>UTF8</c>, <c>GEOMETRY</c>, or <c>GEOGRAPHY</c>).</summary>
    public string? ConvertedType { get; init; }

    /// <summary>Optional CRS metadata carried by Parquet native <c>GEOMETRY</c> or <c>GEOGRAPHY</c> logical types.</summary>
    public string? Crs { get; init; }

    /// <summary>Optional edge interpolation algorithm carried by a Parquet native <c>GEOGRAPHY</c> logical type (for example <c>SPHERICAL</c>, <c>VINCENTY</c>, <c>THOMAS</c>, <c>ANDOYER</c>, or <c>KARNEY</c>).</summary>
    public string? EdgeAlgorithm { get; init; }

    /// <summary>Whether values in this column may be null.</summary>
    public bool IsOptional { get; init; }

    internal ParquetSchemaPath Path { get; init; }

    internal int FixedLength { get; init; }

    internal ParquetDecimalType? Decimal { get; init; }
}

/// <summary>GeoParquet column metadata entry from the <c>geo</c> footer JSON.</summary>
public sealed record GeoParquetColumnMetadata
{
    /// <summary>Geometry encoding (for example <c>WKB</c>, <c>point</c>, <c>polygon</c>).</summary>
    public required string Encoding { get; init; }

    /// <summary>Declared geometry types present in the column.</summary>
    public IReadOnlyList<string> GeometryTypes { get; init; } = [];

    /// <summary>Bounding box envelope parsed from <c>bbox</c>, when present.</summary>
    public Envelope? BoundingBox { get; init; }

    /// <summary>Edge interpretation (<c>planar</c> or <c>spherical</c>), when declared.</summary>
    public string? Edges { get; init; }

    /// <summary>Polygon ring orientation (for example <c>counterclockwise</c>), when declared.</summary>
    public string? Orientation { get; init; }

    /// <summary>Resolved CRS identifier (for example <c>EPSG:4326</c> or <c>OGC:CRS84</c>), when available.</summary>
    public string? Crs { get; init; }

    /// <summary>Numeric SRID extracted from PROJJSON CRS metadata, when available.</summary>
    public int? Srid { get; init; }

    /// <summary>Raw PROJJSON CRS JSON object, when present.</summary>
    public JsonElement? RawCrs { get; init; }
}

/// <summary>Parsed GeoParquet <c>geo</c> key-value metadata block.</summary>
public sealed record GeoParquetMetadata
{
    /// <summary>GeoParquet specification version (for example <c>1.0.0</c>, <c>1.1.0</c>, or <c>2.0.0</c>).</summary>
    public required string Version { get; init; }

    /// <summary>Name of the primary geometry column.</summary>
    public required string PrimaryColumn { get; init; }

    /// <summary>Geometry column metadata keyed by column name.</summary>
    public IReadOnlyDictionary<string, GeoParquetColumnMetadata> Columns { get; init; } =
        new Dictionary<string, GeoParquetColumnMetadata>(StringComparer.Ordinal);
}

/// <summary>Combined Parquet file footer and GeoParquet metadata.</summary>
public sealed record GeoParquetFileMetadata
{
    /// <summary>Parquet format version declared in the footer.</summary>
    public int FormatVersion { get; init; }

    /// <summary>Total row count across all row groups.</summary>
    public long RowCount { get; init; }

    /// <summary>Number of row groups in the file.</summary>
    public int RowGroupCount { get; init; }

    /// <summary>Writer identifier (<c>created_by</c>), when declared.</summary>
    public string? CreatedBy { get; init; }

    /// <summary>Leaf columns declared in the Parquet schema.</summary>
    public IReadOnlyList<ParquetSchemaColumn> Columns { get; init; } = [];

    /// <summary>Key-value metadata pairs stored in the Parquet footer.</summary>
    public IReadOnlyDictionary<string, string?> KeyValueMetadata { get; init; } =
        new Dictionary<string, string?>(StringComparer.Ordinal);

    /// <summary>Parsed GeoParquet <c>geo</c> metadata, when present.</summary>
    public GeoParquetMetadata? Geo { get; init; }
}
