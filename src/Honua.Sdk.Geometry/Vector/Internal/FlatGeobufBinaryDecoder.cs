// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using NetTopologySuite.Geometries;
using NtsGeometry = NetTopologySuite.Geometries.Geometry;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static class FlatGeobufBinaryDecoder
{
    private const int PackedRTreeNodeSizeBytes = 40;
    private const int PartOffsetSizeBytes = 4;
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

        UInt128 nodeSize = Math.Max(indexNodeSize, (ushort)2);
        UInt128 levelSize = featuresCount;
        var totalNodes = levelSize;
        do
        {
            levelSize = (levelSize + nodeSize - 1) / nodeSize;
            totalNodes += levelSize;
            if (totalNodes > ulong.MaxValue / PackedRTreeNodeSizeBytes)
            {
                throw new InvalidDataException("FlatGeobuf spatial index size overflows supported bounds.");
            }
        }
        while (levelSize > 1);

        return (ulong)(totalNodes * PackedRTreeNodeSizeBytes);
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
            geometry = DecodeGeometry(geomTable, header.GeometryType, new PartContext(factory, new PartBudget(buffer.Length / PartOffsetSizeBytes)));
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
        PartContext context)
    {
        var factory = context.Factory;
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
            FlatGeobufGeometryType.MultiPolygon or FlatGeobufGeometryType.PolyhedralSurface => BuildMultiPolygon(geomTable, context),
            FlatGeobufGeometryType.GeometryCollection => factory.CreateGeometryCollection([.. DecodeParts<NtsGeometry>(geomTable, context)]),
            FlatGeobufGeometryType.CircularString => factory.CreateLineString(CurvePositions.FromArcs(coords)),
            FlatGeobufGeometryType.CompoundCurve => factory.CreateLineString(
                CurvePositions.Join(DecodeParts<LineString>(geomTable, context).Select(static part => part.Coordinates))),
            FlatGeobufGeometryType.CurvePolygon => BuildCurvePolygon(geomTable, context),
            FlatGeobufGeometryType.MultiCurve => factory.CreateMultiLineString([.. DecodeParts<LineString>(geomTable, context)]),
            FlatGeobufGeometryType.MultiSurface => factory.CreateMultiPolygon([.. DecodeParts<Polygon>(geomTable, context)]),
            FlatGeobufGeometryType.Tin => factory.CreateMultiPolygon(
                [.. RingsOf(coords, ends).Select(triangle => factory.CreatePolygon(EnsureClosedRing(triangle)))]),
            FlatGeobufGeometryType.Unknown when coords.Length <= 1 && !geomTable.TryGetTableVector(7, out _, out _) => coords.Length == 1 ? factory.CreatePoint(coords[0]) : null,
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

    private static MultiPolygon BuildMultiPolygon(FlatBufferTableReader geomTable, PartContext context)
    {
        if (!TryGetParts(geomTable, out var dataPos, out var count))
        {
            return context.Factory.CreateMultiPolygon();
        }

        context.Budget.Take(count);
        var polygons = new Polygon[count];
        for (var i = 0; i < count; i++)
        {
            var partTable = geomTable.ReadTableVectorElement(dataPos, i);
            polygons[i] = BuildPolygon(BuildCoordinates(partTable), partTable.ReadUInt32Vector(0), context.Factory);
        }

        return context.Factory.CreateMultiPolygon(polygons);
    }

    private static Polygon BuildCurvePolygon(FlatBufferTableReader geomTable, PartContext context)
    {
        LinearRing[] rings = [.. DecodeParts<LineString>(geomTable, context).Select(ring => context.Factory.CreateLinearRing(ring.Coordinates))];
        return context.Factory.CreatePolygon(rings.FirstOrDefault(), [.. rings.Skip(1)]);
    }

    private static bool TryGetParts(FlatBufferTableReader geomTable, out int dataPos, out int count)
    {
        var hasParts = geomTable.TryGetTableVector(7, out dataPos, out count);
        return hasParts || geomTable.ReadDoubleVector(1).Length == 0
            ? hasParts
            : throw new InvalidDataException("A FlatGeobuf geometry of several parts holds positions but no parts.");
    }

    private static List<T> DecodeParts<T>(FlatBufferTableReader geomTable, PartContext context)
        where T : NtsGeometry
    {
        var parts = new List<T>();
        if (!TryGetParts(geomTable, out var dataPos, out var count))
        {
            return parts;
        }

        var inner = context.Nest();
        context.Budget.Take(count);
        for (var i = 0; i < count; i++)
        {
            var part = DecodeGeometry(geomTable.ReadTableVectorElement(dataPos, i), FlatGeobufGeometryType.Unknown, inner);
            if (part is not null)
            {
                parts.Add(part as T ?? throw new InvalidDataException($"A FlatGeobuf geometry holds a {part.GeometryType} where a {typeof(T).Name} belongs."));
            }
        }

        return parts;
    }

    // Writers leave out the ends of a single ring.
    private static List<Coordinate[]> RingsOf(Coordinate[] coords, uint[] ends)
        => ends.Length == 0 && coords.Length > 0 ? [coords] : SliceRanges(coords, ends);

    private static List<Coordinate[]> SliceRanges(Coordinate[] coords, uint[] ends)
    {
        var result = new List<Coordinate[]>(ends.Length);
        var start = 0;
        for (var i = 0; i < ends.Length; i++)
        {
            if (ends[i] > (uint)coords.Length || (int)ends[i] < start)
            {
                throw new InvalidDataException("FlatGeobuf geometry ring/part end index is out of bounds.");
            }

            var end = (int)ends[i];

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

    // The parts are decoded recursively, and a stack overflow cannot be caught.
    private readonly record struct PartContext(GeometryFactory Factory, PartBudget Budget, int Depth = 0)
    {
        private const int DeepestNesting = 64;

        public PartContext Nest() => Depth < DeepestNesting
            ? this with { Depth = Depth + 1 }
            : throw new NotSupportedException($"The FlatGeobuf geometry nests parts deeper than {DeepestNesting} levels.");
    }

    // Each part takes an offset in the message. A message that yields more parts reads the same ones again.
    private sealed class PartBudget(int partsLeft)
    {
        private int _partsLeft = partsLeft;

        public void Take(int count)
        {
            _partsLeft -= count;
            if (_partsLeft < 0)
            {
                throw new InvalidDataException("The FlatGeobuf geometry refers to the same parts more than once.");
            }
        }
    }
}
