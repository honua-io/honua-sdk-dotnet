// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Vector;

/// <summary>FlatGeobuf v3 column data types.</summary>
[SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Matches FlatGeobuf v3 specification column data type names.")]
public enum FlatGeobufColumnType
{
    /// <summary>Signed 8-bit integer.</summary>
    Int8 = 0,

    /// <summary>Unsigned 8-bit integer.</summary>
    UInt8 = 1,

    /// <summary>Boolean value.</summary>
    Boolean = 2,

    /// <summary>Signed 16-bit integer.</summary>
    Int16 = 3,

    /// <summary>Unsigned 16-bit integer.</summary>
    UInt16 = 4,

    /// <summary>Signed 32-bit integer.</summary>
    Int32 = 5,

    /// <summary>Unsigned 32-bit integer.</summary>
    UInt32 = 6,

    /// <summary>Signed 64-bit integer.</summary>
    Int64 = 7,

    /// <summary>Unsigned 64-bit integer.</summary>
    UInt64 = 8,

    /// <summary>32-bit IEEE 754 floating-point number.</summary>
    Float32 = 9,

    /// <summary>64-bit IEEE 754 floating-point number.</summary>
    Float64 = 10,

    /// <summary>UTF-8 string.</summary>
    Utf8String = 11,

    /// <summary>UTF-8 JSON string.</summary>
    Json = 12,

    /// <summary>ISO-8601 date-time string.</summary>
    DateTime = 13,

    /// <summary>Opaque binary blob.</summary>
    Binary = 14,
}

/// <summary>FlatGeobuf v3 geometry types.</summary>
public enum FlatGeobufGeometryType
{
    /// <summary>Geometry type varies per feature.</summary>
    Unknown = 0,

    /// <summary>Single point.</summary>
    Point = 1,

    /// <summary>Single line string.</summary>
    LineString = 2,

    /// <summary>Single polygon.</summary>
    Polygon = 3,

    /// <summary>Collection of points.</summary>
    MultiPoint = 4,

    /// <summary>Collection of line strings.</summary>
    MultiLineString = 5,

    /// <summary>Collection of polygons.</summary>
    MultiPolygon = 6,

    /// <summary>Heterogeneous geometry collection.</summary>
    GeometryCollection = 7,

    /// <summary>String of circular arcs, read as a line string.</summary>
    CircularString = 8,

    /// <summary>Curve of straight and circular parts, read as a line string.</summary>
    CompoundCurve = 9,

    /// <summary>Polygon with curved rings, read as a polygon.</summary>
    CurvePolygon = 10,

    /// <summary>Collection of curves, read as a multi line string.</summary>
    MultiCurve = 11,

    /// <summary>Collection of polygons with curved rings, read as a multi polygon.</summary>
    MultiSurface = 12,

    /// <summary>Curve of an unstated kind, which the reader refuses.</summary>
    Curve = 13,

    /// <summary>Surface of an unstated kind, which the reader refuses.</summary>
    Surface = 14,

    /// <summary>Surface of polygons, read as a multi polygon.</summary>
    PolyhedralSurface = 15,

    /// <summary>Surface of triangles, read as a multi polygon.</summary>
    Tin = 16,

    /// <summary>Single triangle, read as a polygon.</summary>
    Triangle = 17,
}

/// <summary>Column definition declared in a FlatGeobuf header or feature.</summary>
public sealed record FlatGeobufColumn
{
    /// <summary>Column name.</summary>
    public required string Name { get; init; }

    /// <summary>FlatGeobuf scalar or binary column type.</summary>
    public required FlatGeobufColumnType Type { get; init; }

    /// <summary>Whether the column permits null/absent values.</summary>
    public bool Nullable { get; init; } = true;
}

/// <summary>Parsed FlatGeobuf v3 header metadata.</summary>
public sealed record FlatGeobufHeaderMetadata
{
    /// <summary>Dataset or layer name, when declared.</summary>
    public string? Name { get; init; }

    /// <summary>Declared geometry type for features in the dataset.</summary>
    public FlatGeobufGeometryType GeometryType { get; init; }

    /// <summary>Whether coordinates include Z elevation values.</summary>
    public bool HasZ { get; init; }

    /// <summary>Whether coordinates include M measure values.</summary>
    public bool HasM { get; init; }

    /// <summary>Total feature count declared in the header (0 when unknown).</summary>
    public ulong FeaturesCount { get; init; }

    /// <summary>Packed Hilbert R-tree branching factor (0 when no spatial index is present).</summary>
    public ushort IndexNodeSize { get; init; }

    /// <summary>Dataset bounding envelope, when present.</summary>
    public Envelope? Envelope { get; init; }

    /// <summary>CRS authority and code string (for example <c>EPSG:4326</c>), when present.</summary>
    public string? Crs { get; init; }

    /// <summary>Numeric SRID resolved from the CRS header, when present.</summary>
    public int? Srid { get; init; }

    /// <summary>Column schema declared in the header.</summary>
    public IReadOnlyList<FlatGeobufColumn> Columns { get; init; } = [];
}
