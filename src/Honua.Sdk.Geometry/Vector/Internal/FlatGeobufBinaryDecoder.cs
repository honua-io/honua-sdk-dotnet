// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using NetTopologySuite.Geometries;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static class FlatGeobufBinaryDecoder
{
    private const int PackedRTreeNodeSizeBytes = 40;
    private static ReadOnlySpan<byte> MagicPrefix => [0x66, 0x67, 0x62, 0x03, 0x66, 0x67, 0x62];

    internal static void ValidateMagic(ReadOnlySpan<byte> magic)
    {
        if (magic.Length < 8 || !magic[..7].SequenceEqual(MagicPrefix))
        {
            throw new InvalidDataException("Stream does not start with valid FlatGeobuf v3 magic bytes.");
        }
    }

    internal static FlatGeobufHeaderMetadata DecodeHeader(ReadOnlySpan<byte> buffer)
    {
        var table = FlatBufferTableReader.ReadRoot(buffer);
        var envelopeValues = table.ReadDoubleVector(1);
        Envelope? envelope = envelopeValues.Length >= 4
            ? new Envelope(envelopeValues[0], envelopeValues[2], envelopeValues[1], envelopeValues[3])
            : null;

        var columns = ReadColumns(table, 7);
        var (crs, srid) = ReadCrs(table, 10);

        return new FlatGeobufHeaderMetadata
        {
            Name = table.ReadString(0),
            Envelope = envelope,
            GeometryType = (FlatGeobufGeometryType)table.ReadByte(2),
            HasZ = table.ReadBoolOrFalse(3),
            HasM = table.ReadBoolOrFalse(4),
            Columns = columns,
            FeaturesCount = table.ReadUInt64(8),
            IndexNodeSize = table.ReadUInt16(9, 16),
            Crs = crs,
            Srid = srid,
        };
    }

    internal static ulong ComputeSpatialIndexSize(ulong featuresCount, ushort indexNodeSize)
    {
        if (featuresCount == 0 || indexNodeSize == 0)
        {
            return 0;
        }

        ulong nodeSize = Math.Max(indexNodeSize, (ushort)2);
        var levelSize = featuresCount;
        var totalNodes = levelSize;
        do
        {
            levelSize = (levelSize + nodeSize - 1) / nodeSize;
            totalNodes = checked(totalNodes + levelSize);
        }
        while (levelSize > 1);

        return checked(totalNodes * PackedRTreeNodeSizeBytes);
    }

    internal static VectorPayloadFeature DecodeFeature(
        ReadOnlySpan<byte> buffer,
        FlatGeobufHeaderMetadata header,
        GeometryFactory factory)
    {
        var table = FlatBufferTableReader.ReadRoot(buffer);
        var columns = table.TryGetTableVector(2, out _, out _)
            ? ReadColumns(table, 2)
            : header.Columns;

        NtsGeometry? geometry = null;
        if (table.TryReadTable(0, out var geomTable))
        {
            geometry = DecodeGeometry(geomTable, header.GeometryType, factory);
        }

        var propertiesBytes = table.ReadByteVector(1);
        var attributes = FlatGeobufPropertyDecoder.DecodeProperties(propertiesBytes, columns);

        return new VectorPayloadFeature
        {
            Attributes = attributes,
            Geometry = geometry,
            Crs = header.Crs,
            NativeTypeName = header.Name,
        };
    }

    private static FlatGeobufColumn[] ReadColumns(FlatBufferTableReader parent, int slot)
    {
        if (!parent.TryGetTableVector(slot, out var dataPos, out var count))
        {
            return [];
        }

        var columns = new FlatGeobufColumn[count];
        for (var i = 0; i < count; i++)
        {
            var colTable = parent.ReadTableVectorElement(dataPos, i);
            columns[i] = new FlatGeobufColumn
            {
                Name = colTable.ReadString(0) ?? $"column_{i}",
                Type = (FlatGeobufColumnType)colTable.ReadByte(1),
                Nullable = colTable.ReadBoolOrTrue(7),
            };
        }

        return columns;
    }

    private static (string? Crs, int? Srid) ReadCrs(FlatBufferTableReader headerTable, int slot)
    {
        if (!headerTable.TryReadTable(slot, out var crsTable))
        {
            return (null, null);
        }

        var org = crsTable.ReadString(0);
        var code = crsTable.ReadInt32(1);
        var codeString = crsTable.ReadString(5);

        if (code > 0)
        {
            return AuthorityCrs.Resolve(org, code.ToString(CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrWhiteSpace(org) && !string.IsNullOrWhiteSpace(codeString))
        {
            return AuthorityCrs.Resolve(org, codeString);
        }

        return (crsTable.ReadString(2), null);
    }

    private static NtsGeometry? DecodeGeometry(
        FlatBufferTableReader geomTable,
        FlatGeobufGeometryType headerType,
        GeometryFactory factory)
    {
        var type = (FlatGeobufGeometryType)geomTable.ReadByte(6);
        if (type == FlatGeobufGeometryType.Unknown)
        {
            type = headerType;
        }

        var ends = geomTable.ReadUInt32Vector(0);
        var coords = BuildCoordinates(geomTable);

        return type switch
        {
            FlatGeobufGeometryType.Point => coords.Length > 0 ? factory.CreatePoint(coords[0]) : factory.CreatePoint(),
            FlatGeobufGeometryType.LineString => factory.CreateLineString(coords),
            FlatGeobufGeometryType.Polygon or FlatGeobufGeometryType.Triangle => BuildPolygon(coords, ends, factory),
            FlatGeobufGeometryType.MultiPoint => factory.CreateMultiPointFromCoords(coords),
            FlatGeobufGeometryType.MultiLineString => BuildMultiLineString(coords, ends, factory),
            FlatGeobufGeometryType.MultiPolygon or FlatGeobufGeometryType.PolyhedralSurface => BuildMultiPolygon(geomTable, factory),
            FlatGeobufGeometryType.GeometryCollection => factory.CreateGeometryCollection([.. DecodeParts(geomTable, factory)]),
            FlatGeobufGeometryType.CircularString => factory.CreateLineString(CurvePositions.FromArcs(coords)),
            FlatGeobufGeometryType.CompoundCurve => factory.CreateLineString(
                CurvePositions.Join(DecodeParts(geomTable, factory).Select(static part => part.Coordinates))),
            FlatGeobufGeometryType.CurvePolygon => BuildCurvePolygon(geomTable, factory),
            FlatGeobufGeometryType.MultiCurve => factory.CreateMultiLineString([.. DecodeParts(geomTable, factory).Cast<LineString>()]),
            FlatGeobufGeometryType.MultiSurface => factory.CreateMultiPolygon([.. DecodeParts(geomTable, factory).Cast<Polygon>()]),
            FlatGeobufGeometryType.Tin => factory.CreateMultiPolygon(
                [.. SliceRanges(coords, ends).Select(triangle => factory.CreatePolygon(EnsureClosedRing(triangle)))]),
            FlatGeobufGeometryType.Unknown when coords.Length <= 1 => coords.Length == 1 ? factory.CreatePoint(coords[0]) : null,
            _ => throw new NotSupportedException($"The FlatGeobuf geometry type '{type}' is not supported."),
        };
    }

    private static Coordinate[] BuildCoordinates(FlatBufferTableReader geomTable)
    {
        var xy = geomTable.ReadDoubleVector(1);
        if (xy.Length < 2)
        {
            return [];
        }

        var z = geomTable.ReadDoubleVector(2);
        var m = geomTable.ReadDoubleVector(3);
        var count = xy.Length / 2;
        var hasZ = z.Length >= count;
        var hasM = m.Length >= count;

        var coords = new Coordinate[count];
        for (var i = 0; i < count; i++)
        {
            var x = xy[i * 2];
            var y = xy[(i * 2) + 1];
            coords[i] = (hasZ, hasM) switch
            {
                (true, true) => new CoordinateZM(x, y, z[i], m[i]),
                (true, false) => new CoordinateZ(x, y, z[i]),
                (false, true) => new CoordinateM(x, y, m[i]),
                _ => new Coordinate(x, y),
            };
        }

        return coords;
    }

    private static Polygon BuildPolygon(Coordinate[] coords, uint[] ends, GeometryFactory factory)
    {
        if (coords.Length == 0)
        {
            return factory.CreatePolygon();
        }

        if (ends.Length <= 1)
        {
            return factory.CreatePolygon(EnsureClosedRing(coords));
        }

        var rings = SliceRanges(coords, ends);
        var shell = factory.CreateLinearRing(EnsureClosedRing(rings[0]));
        var holes = new LinearRing[rings.Count - 1];
        for (var i = 1; i < rings.Count; i++)
        {
            holes[i - 1] = factory.CreateLinearRing(EnsureClosedRing(rings[i]));
        }

        return factory.CreatePolygon(shell, holes);
    }

    private static MultiLineString BuildMultiLineString(Coordinate[] coords, uint[] ends, GeometryFactory factory)
    {
        if (coords.Length == 0)
        {
            return factory.CreateMultiLineString();
        }

        if (ends.Length <= 1)
        {
            return factory.CreateMultiLineString([factory.CreateLineString(coords)]);
        }

        var parts = SliceRanges(coords, ends);
        var lines = new LineString[parts.Count];
        for (var i = 0; i < parts.Count; i++)
        {
            lines[i] = factory.CreateLineString(parts[i]);
        }

        return factory.CreateMultiLineString(lines);
    }

    private static MultiPolygon BuildMultiPolygon(FlatBufferTableReader geomTable, GeometryFactory factory)
    {
        if (!geomTable.TryGetTableVector(7, out var dataPos, out var count))
        {
            return factory.CreateMultiPolygon();
        }

        var polygons = new Polygon[count];
        for (var i = 0; i < count; i++)
        {
            var partTable = geomTable.ReadTableVectorElement(dataPos, i);
            polygons[i] = BuildPolygon(BuildCoordinates(partTable), partTable.ReadUInt32Vector(0), factory);
        }

        return factory.CreateMultiPolygon(polygons);
    }

    private static Polygon BuildCurvePolygon(FlatBufferTableReader geomTable, GeometryFactory factory)
    {
        LinearRing[] rings = [.. DecodeParts(geomTable, factory).Select(ring => factory.CreateLinearRing(ring.Coordinates))];
        return factory.CreatePolygon(rings.FirstOrDefault(), [.. rings.Skip(1)]);
    }

    private static List<NtsGeometry> DecodeParts(FlatBufferTableReader geomTable, GeometryFactory factory)
    {
        var parts = new List<NtsGeometry>();
        if (!geomTable.TryGetTableVector(7, out var dataPos, out var count))
        {
            return parts;
        }

        for (var i = 0; i < count; i++)
        {
            var partTable = geomTable.ReadTableVectorElement(dataPos, i);
            if (DecodeGeometry(partTable, FlatGeobufGeometryType.Unknown, factory) is { } parsed)
            {
                parts.Add(parsed);
            }
        }

        return parts;
    }

    private static List<Coordinate[]> SliceRanges(Coordinate[] coords, uint[] ends)
    {
        var result = new List<Coordinate[]>(ends.Length);
        var start = 0;
        for (var i = 0; i < ends.Length; i++)
        {
            var end = checked((int)ends[i]);
            if (end < start || end > coords.Length)
            {
                throw new InvalidDataException("FlatGeobuf geometry ring/part end index is out of bounds.");
            }

            result.Add(coords[start..end]);
            start = end;
        }

        return result;
    }

    private static Coordinate[] EnsureClosedRing(Coordinate[] ring)
    {
        if (ring.Length >= 4 && ring[0].Equals2D(ring[^1]))
        {
            return ring;
        }

        if (ring.Length == 0)
        {
            return ring;
        }

        var closed = new Coordinate[ring.Length + 1];
        Array.Copy(ring, closed, ring.Length);
        closed[^1] = ring[0].Copy();
        return closed;
    }
}
