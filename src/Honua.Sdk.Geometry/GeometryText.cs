// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using NetTopologySuite.IO;

namespace Honua.Sdk.Geometry;

/// <summary>
/// Reads and writes common text and binary geometry representations.
/// </summary>
public static class GeometryText
{
    /// <summary>
    /// Reads a Well-Known Text geometry.
    /// </summary>
    public static NetTopologySuite.Geometries.Geometry ReadWkt(string wkt)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wkt);

        var geometry = new WKTReader().Read(wkt);
        if (geometry.Coordinates.Any(static c => double.IsInfinity(c.X) || double.IsInfinity(c.Y)))
        {
            throw new ArgumentException("WKT geometry coordinates must not be infinite.", nameof(wkt));
        }

        return geometry;
    }

    /// <summary>
    /// Writes a geometry as Well-Known Text.
    /// </summary>
    public static string WriteWkt(NetTopologySuite.Geometries.Geometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        return new WKTWriter(4).Write(geometry);
    }

    /// <summary>
    /// Reads a Well-Known Binary geometry.
    /// </summary>
    public static NetTopologySuite.Geometries.Geometry ReadWkb(byte[] wkb)
    {
        ArgumentNullException.ThrowIfNull(wkb);

        return new WKBReader().Read(wkb);
    }

    /// <summary>
    /// Writes a geometry as Well-Known Binary.
    /// </summary>
    public static byte[] WriteWkb(
        NetTopologySuite.Geometries.Geometry geometry,
        ByteOrder byteOrder = ByteOrder.LittleEndian,
        bool includeSrid = false)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        return new WKBWriter(byteOrder, includeSrid, emitZ: true, emitM: true).Write(geometry);
    }
}
