// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Globalization;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static partial class ParquetThriftFooterParser
{
    internal const int TypeBoolean = 0;
    internal const int TypeInt32 = 1;
    internal const int TypeInt64 = 2;
    internal const int TypeInt96 = 3;
    internal const int TypeFloat = 4;
    internal const int TypeDouble = 5;
    internal const int TypeByteArray = 6;
    internal const int TypeFixedLengthByteArray = 7;
    internal const int CodecUncompressed = 0;
    internal const int CodecSnappy = 1;
    internal const int CodecGzip = 2;
    internal const int CodecZstd = 6;
    internal const int PageTypeDataPage = 0;
    internal const int PageTypeDictionaryPage = 2;
    internal const int PageTypeDataPageV2 = 3;
    internal const int EncodingPlain = 0;
    internal const int EncodingPlainDictionary = 2;
    internal const int EncodingRle = 3;
    internal const int EncodingDeltaBinaryPacked = 5;
    internal const int EncodingDeltaLengthByteArray = 6;
    internal const int EncodingDeltaByteArray = 7;
    internal const int EncodingRleDictionary = 8;
    internal const int EncodingByteStreamSplit = 9;
    internal const string DateTypeName = "DATE";
    internal const string TextTypeName = "UTF8";
    internal const string EnumTypeName = "ENUM";
    internal const string JsonTypeName = "JSON";
    internal const string DecimalTypeName = "DECIMAL";

    private static ReadOnlySpan<byte> ParquetMagic => "PAR1"u8;

    internal static bool HasValidMagic(ReadOnlySpan<byte> bytes) => bytes.SequenceEqual(ParquetMagic);

    internal static ParsedParquetFooter ParseFooter(ReadOnlySpan<byte> fileBytes)
    {
        if (fileBytes.Length < 12
            || !fileBytes[..4].SequenceEqual(ParquetMagic)
            || !fileBytes[^4..].SequenceEqual(ParquetMagic))
        {
            throw new InvalidDataException("Payload is not a valid Parquet file (missing PAR1 header/footer magic).");
        }

        var footerLength = ReadFooterLengthFromTrailer(fileBytes[^8..]);
        if (footerLength <= 0 || footerLength > fileBytes.Length - 12)
        {
            throw new InvalidDataException($"Invalid Parquet footer length: {footerLength}.");
        }

        return ParseFooterPayload(fileBytes.Slice(fileBytes.Length - 8 - footerLength, footerLength));
    }

    internal static int ReadFooterLengthFromTrailer(ReadOnlySpan<byte> trailer)
    {
        if (trailer.Length != 8 || !trailer[4..].SequenceEqual(ParquetMagic))
        {
            throw new InvalidDataException("Payload is not a valid Parquet file (missing PAR1 footer magic).");
        }

        var footerLength = BinaryPrimitives.ReadInt32LittleEndian(trailer[..4]);
        return footerLength > 0
            ? footerLength
            : throw new InvalidDataException($"Invalid Parquet footer length: {footerLength}.");
    }

    internal static ParsedParquetFooter ParseFooterPayload(ReadOnlySpan<byte> footerSpan)
    {
        var reader = new ThriftCompactReader(footerSpan);
        return ReadFileMetaData(ref reader);
    }

    internal static string MapPhysicalTypeName(int type) => type switch
    {
        TypeBoolean => "BOOLEAN",
        TypeInt32 => "INT32",
        TypeInt64 => "INT64",
        TypeInt96 => ParquetTimestamp.Int96TypeName,
        TypeFloat => "FLOAT",
        TypeDouble => "DOUBLE",
        TypeByteArray => "BYTE_ARRAY",
        TypeFixedLengthByteArray => "FIXED_LEN_BYTE_ARRAY",
        _ => $"UNKNOWN({type})",
    };

    internal static string MapCodecName(int codec) => codec switch
    {
        CodecUncompressed => "UNCOMPRESSED",
        1 => "SNAPPY",
        CodecGzip => "GZIP",
        3 => "LZO",
        4 => "BROTLI",
        5 => "LZ4",
        CodecZstd => "ZSTD",
        7 => "LZ4_RAW",
        _ => $"CODEC({codec})",
    };

    private static ParsedParquetFooter ReadFileMetaData(ref ThriftCompactReader reader)
    {
        var version = 0;
        long numRows = 0;
        string? createdBy = null;
        var columns = new List<ParquetSchemaColumn>();
        var rowGroups = new List<ParquetRowGroupMeta>();
        var kvMetadata = new Dictionary<string, string?>(StringComparer.Ordinal);
        short lastField = 0;

        while (reader.TryReadFieldHeader(ref lastField, out var fieldId, out var fieldType))
        {
            switch (fieldId)
            {
                case 1: version = reader.ReadInt32(); break;
                case 2: ReadSchemaList(ref reader, columns); break;
                case 3: numRows = reader.ReadInt64(); break;
                case 4: ReadRowGroupList(ref reader, rowGroups); break;
                case 5: ReadKeyValueList(ref reader, kvMetadata); break;
                case 6: createdBy = reader.ReadString(); break;
                default: reader.SkipValue(fieldType); break;
            }
        }

        GeoParquetMetadata? geo = kvMetadata.TryGetValue("geo", out var geoJson) && !string.IsNullOrWhiteSpace(geoJson)
            ? GeoParquetMetadataParser.Parse(geoJson)
            : null;

        var metadata = new GeoParquetFileMetadata
        {
            FormatVersion = version,
            RowCount = numRows,
            RowGroupCount = rowGroups.Count,
            CreatedBy = createdBy,
            Columns = columns,
            KeyValueMetadata = kvMetadata,
            Geo = geo,
        };
        return new ParsedParquetFooter(metadata, rowGroups);
    }

    private static void ReadSchemaList(ref ThriftCompactReader reader, List<ParquetSchemaColumn> columns)
    {
        var (_, count) = reader.ReadListHeader();
        var groups = new ParquetSchemaGroups();
        for (var i = 0; i < count; i++)
        {
            var element = ReadSchemaElement(ref reader);
            if (i == 0)
            {
                groups.EnterRoot(element.ChildCount);
                continue;
            }

            var path = groups.Enter(element.Name ?? string.Empty, element.RepetitionType, element.ChildCount);
            if (element.PhysicalType is { } physicalType && !string.IsNullOrWhiteSpace(element.Name))
            {
                columns.Add(new ParquetSchemaColumn
                {
                    Name = path.Name,
                    PhysicalType = MapPhysicalTypeName(physicalType),
                    ConvertedType = element.TypeName,
                    Crs = element.Crs,
                    EdgeAlgorithm = element.EdgeAlgorithm,
                    IsOptional = element.RepetitionType == 1,
                    Path = path,
                    FixedLength = element.FixedLength,
                    Decimal = element.Decimal,
                });
            }
        }
    }

    private static SchemaElement ReadSchemaElement(ref ThriftCompactReader reader)
    {
        var element = default(SchemaElement);
        int? convertedType = null;
        string? logicalType = null;
        ParquetDecimalType? logicalDecimal = null;
        string? logicalCrs = null;
        string? logicalEdgeAlgorithm = null;
        var scale = 0;
        var precision = 0;
        short last = 0;
        while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
        {
            switch (fid)
            {
                case 1: element = element with { PhysicalType = reader.ReadInt32() }; break;
                case 2: element = element with { FixedLength = reader.ReadInt32() }; break;
                case 3: element = element with { RepetitionType = reader.ReadInt32() }; break;
                case 4: element = element with { Name = reader.ReadString() }; break;
                case 5: element = element with { ChildCount = reader.ReadInt32() }; break;
                case 6: convertedType = reader.ReadInt32(); break;
                case 7: scale = reader.ReadInt32(); break;
                case 8: precision = reader.ReadInt32(); break;
                case 10: (logicalType, logicalDecimal, logicalCrs, logicalEdgeAlgorithm) = ReadLogicalType(ref reader); break;
                default: reader.SkipValue(ft); break;
            }
        }

        var typeName = logicalType ?? MapConvertedTypeName(convertedType);
        return element with
        {
            TypeName = typeName,
            Decimal = typeName == DecimalTypeName ? logicalDecimal ?? new ParquetDecimalType(precision, scale) : null,
            Crs = logicalCrs,
            EdgeAlgorithm = logicalEdgeAlgorithm,
        };
    }

    private static (string? TypeName, ParquetDecimalType? Decimal, string? Crs, string? EdgeAlgorithm) ReadLogicalType(ref ThriftCompactReader reader)
    {
        string? result = null;
        ParquetDecimalType? decimalType = null;
        string? crs = null;
        string? edgeAlgorithm = null;
        short last = 0;
        while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
        {
            switch (fid)
            {
                case 1:
                    reader.SkipValue(ft);
                    result = TextTypeName;
                    break;
                case 4:
                    reader.SkipValue(ft);
                    result = EnumTypeName;
                    break;
                case 5:
                    decimalType = ReadDecimalLogicalType(ref reader);
                    result = DecimalTypeName;
                    break;
                case 6:
                    reader.SkipValue(ft);
                    result = DateTypeName;
                    break;
                case 7:
                    result = ParquetTimeOfDay.TypeName(ReadTimeLogicalType(ref reader).Unit);
                    break;
                case 8:
                    var (unit, isUtc) = ReadTimeLogicalType(ref reader);
                    result = isUtc ? ParquetTimestamp.UtcTypeName(unit) : ParquetTimestamp.LocalTypeName(unit);
                    break;
                case 10:
                    result = ReadIntegerLogicalType(ref reader);
                    break;
                case 12:
                    reader.SkipValue(ft);
                    result = JsonTypeName;
                    break;
                case 22:
                    result = "GEOMETRY";
                    (crs, _) = ReadSpatialLogicalType(ref reader);
                    break;
                case 23:
                    result = "GEOGRAPHY";
                    (crs, edgeAlgorithm) = ReadSpatialLogicalType(ref reader);
                    break;
                default:
                    reader.SkipValue(ft);
                    break;
            }
        }

        return (result, decimalType, crs, edgeAlgorithm);
    }

    private static (string? Crs, string? EdgeAlgorithm) ReadSpatialLogicalType(ref ThriftCompactReader reader)
    {
        string? crs = null;
        string? edgeAlgorithm = null;
        short last = 0;
        while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
        {
            switch (fid)
            {
                case 1: crs = reader.ReadString(); break;
                case 2: edgeAlgorithm = MapEdgeAlgorithmName(reader.ReadInt32()); break;
                default: reader.SkipValue(ft); break;
            }
        }

        return (crs, edgeAlgorithm);
    }

    private static string MapEdgeAlgorithmName(int algorithm) => algorithm switch
    {
        0 => "SPHERICAL",
        1 => "VINCENTY",
        2 => "THOMAS",
        3 => "ANDOYER",
        4 => "KARNEY",
        _ => $"UNKNOWN({algorithm})",
    };

    private static ParquetDecimalType ReadDecimalLogicalType(ref ThriftCompactReader reader)
    {
        var precision = 0;
        var scale = 0;
        short last = 0;
        while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
        {
            switch (fid)
            {
                case 1: scale = reader.ReadInt32(); break;
                case 2: precision = reader.ReadInt32(); break;
                default: reader.SkipValue(ft); break;
            }
        }

        return new ParquetDecimalType(precision, scale);
    }

    private static (int Unit, bool IsUtc) ReadTimeLogicalType(ref ThriftCompactReader reader)
    {
        const int thriftTrue = 1;
        var isUtc = false;
        var unit = 0;
        short last = 0;
        while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
        {
            switch (fid)
            {
                case 1: isUtc = ft == thriftTrue; break;
                case 2: unit = ReadUnionMember(ref reader); break;
                default: reader.SkipValue(ft); break;
            }
        }

        return (unit, isUtc);
    }

    private static int ReadUnionMember(ref ThriftCompactReader reader)
    {
        var member = 0;
        short last = 0;
        while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
        {
            member = fid;
            reader.SkipValue(ft);
        }

        return member;
    }

    private static string? ReadIntegerLogicalType(ref ThriftCompactReader reader)
    {
        var bitWidth = 0;
        var isSigned = true;
        short last = 0;
        while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
        {
            switch (fid)
            {
                case 1: bitWidth = reader.ReadByte(); break;
                case 2: isSigned = ft == 1; break;
                default: reader.SkipValue(ft); break;
            }
        }

        return isSigned ? null : bitWidth switch
        {
            8 => "UINT_8",
            16 => "UINT_16",
            32 => "UINT_32",
            64 => "UINT_64",
            _ => null,
        };
    }

    private static string? MapConvertedTypeName(int? convertedType) => convertedType switch
    {
        null => null,
        0 => TextTypeName,
        4 => EnumTypeName,
        5 => DecimalTypeName,
        6 => DateTypeName,
        7 => ParquetTimeOfDay.TypeName(1),
        8 => ParquetTimeOfDay.TypeName(2),
        9 => ParquetTimestamp.UtcTypeName(1),
        10 => ParquetTimestamp.UtcTypeName(2),
        11 => "UINT_8",
        12 => "UINT_16",
        13 => "UINT_32",
        14 => "UINT_64",
        19 => JsonTypeName,
        _ => convertedType.Value.ToString(CultureInfo.InvariantCulture),
    };

    private static void ReadRowGroupList(ref ThriftCompactReader reader, List<ParquetRowGroupMeta> rowGroups)
    {
        var (_, count) = reader.ReadListHeader();
        for (var i = 0; i < count; i++)
        {
            var chunks = new List<ParquetColumnChunkMeta>();
            long numRows = 0;
            short last = 0;
            while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
            {
                switch (fid)
                {
                    case 1: ReadColumnChunkList(ref reader, chunks); break;
                    case 3: numRows = reader.ReadInt64(); break;
                    default: reader.SkipValue(ft); break;
                }
            }

            rowGroups.Add(new ParquetRowGroupMeta(numRows, chunks));
        }
    }

    private static void ReadColumnChunkList(ref ThriftCompactReader reader, List<ParquetColumnChunkMeta> chunks)
    {
        var (_, count) = reader.ReadListHeader();
        for (var i = 0; i < count; i++)
        {
            ParquetColumnChunkMeta? meta = null;
            short last = 0;
            while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
            {
                if (fid == 3)
                {
                    meta = ReadColumnMetaData(ref reader);
                }
                else
                {
                    reader.SkipValue(ft);
                }
            }

            if (meta is not null)
            {
                chunks.Add(meta);
            }
        }
    }

    private static ParquetColumnChunkMeta ReadColumnMetaData(ref ThriftCompactReader reader)
    {
        var physicalType = 0;
        var codec = CodecUncompressed;
        long numValues = 0;
        long totalCompressedSize = 0;
        long dataPageOffset = 0;
        long? dictPageOffset = null;
        var pathParts = new List<string>();
        short last = 0;

        while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
        {
            switch (fid)
            {
                case 1: physicalType = reader.ReadInt32(); break;
                case 3:
                    var (_, pathCount) = reader.ReadListHeader();
                    for (var j = 0; j < pathCount; j++)
                    {
                        pathParts.Add(reader.ReadString());
                    }

                    break;
                case 4: codec = reader.ReadInt32(); break;
                case 5: numValues = reader.ReadInt64(); break;
                case 7: totalCompressedSize = reader.ReadInt64(); break;
                case 9: dataPageOffset = reader.ReadInt64(); break;
                case 11: dictPageOffset = reader.ReadInt64(); break;
                default: reader.SkipValue(ft); break;
            }
        }

        return new ParquetColumnChunkMeta(
            string.Join('.', pathParts),
            physicalType,
            codec,
            numValues,
            totalCompressedSize,
            dataPageOffset,
            dictPageOffset);
    }

    private static void ReadKeyValueList(ref ThriftCompactReader reader, Dictionary<string, string?> kv)
    {
        var (_, count) = reader.ReadListHeader();
        for (var i = 0; i < count; i++)
        {
            string? key = null;
            string? value = null;
            short last = 0;
            while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
            {
                switch (fid)
                {
                    case 1: key = reader.ReadString(); break;
                    case 2: value = reader.ReadString(); break;
                    default: reader.SkipValue(ft); break;
                }
            }

            if (key is not null)
            {
                kv[key] = value;
            }
        }
    }

    private readonly record struct SchemaElement(
        string? Name,
        int? PhysicalType,
        int FixedLength,
        int? RepetitionType,
        int ChildCount,
        string? TypeName,
        ParquetDecimalType? Decimal,
        string? Crs,
        string? EdgeAlgorithm);
}
