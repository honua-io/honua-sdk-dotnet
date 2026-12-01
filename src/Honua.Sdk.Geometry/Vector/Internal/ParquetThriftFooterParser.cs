// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal sealed record ParquetColumnChunkMeta(
    string ColumnName,
    int PhysicalType,
    int Codec,
    long NumValues,
    long TotalCompressedSize,
    long DataPageOffset,
    long? DictionaryPageOffset);

internal sealed record ParquetRowGroupMeta(
    long NumRows,
    IReadOnlyList<ParquetColumnChunkMeta> Columns);

internal sealed record ParsedParquetFooter(
    GeoParquetFileMetadata Metadata,
    IReadOnlyList<ParquetRowGroupMeta> RowGroups);

internal readonly record struct ParquetPageHeaderInfo(
    int PageType,
    int UncompressedSize,
    int CompressedSize,
    int NumValues,
    int Encoding,
    int DefLevelsByteLen,
    int RepLevelsByteLen,
    int HeaderLength);

internal static class ParquetThriftFooterParser
{
    internal const int TypeBoolean = 0;
    internal const int TypeInt32 = 1;
    internal const int TypeInt64 = 2;
    internal const int TypeFloat = 4;
    internal const int TypeDouble = 5;
    internal const int TypeByteArray = 6;
    internal const int CodecUncompressed = 0;
    internal const int CodecGzip = 2;
    internal const int PageTypeDataPage = 0;
    internal const int PageTypeDictionaryPage = 2;
    internal const int PageTypeDataPageV2 = 3;
    internal const int EncodingPlain = 0;
    internal const int EncodingPlainDictionary = 2;
    internal const int EncodingRleDictionary = 8;

    private static ReadOnlySpan<byte> ParquetMagic => "PAR1"u8;

    internal static ParsedParquetFooter ParseFooter(ReadOnlySpan<byte> fileBytes)
    {
        if (fileBytes.Length < 12
            || !fileBytes[..4].SequenceEqual(ParquetMagic)
            || !fileBytes[^4..].SequenceEqual(ParquetMagic))
        {
            throw new InvalidDataException("Payload is not a valid Parquet file (missing PAR1 header/footer magic).");
        }

        var footerLength = BinaryPrimitives.ReadInt32LittleEndian(fileBytes[^8..^4]);
        if (footerLength <= 0 || footerLength > fileBytes.Length - 12)
        {
            throw new InvalidDataException($"Invalid Parquet footer length: {footerLength}.");
        }

        var footerSpan = fileBytes.Slice(fileBytes.Length - 8 - footerLength, footerLength);
        var reader = new ThriftCompactReader(footerSpan);
        return ReadFileMetaData(ref reader);
    }

    internal static string MapPhysicalTypeName(int type) => type switch
    {
        TypeBoolean => "BOOLEAN",
        TypeInt32 => "INT32",
        TypeInt64 => "INT64",
        3 => "INT96",
        TypeFloat => "FLOAT",
        TypeDouble => "DOUBLE",
        TypeByteArray => "BYTE_ARRAY",
        7 => "FIXED_LEN_BYTE_ARRAY",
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
        6 => "ZSTD",
        7 => "LZ4_RAW",
        _ => $"CODEC({codec})",
    };

    internal static byte[] DecompressPage(ReadOnlySpan<byte> compressed, int codec, int uncompressedSize, int maxBytes)
    {
        if (uncompressedSize < 0 || uncompressedSize > maxBytes)
        {
            throw new InvalidDataException($"Parquet page uncompressed size {uncompressedSize} exceeds safe limit {maxBytes}.");
        }

        if (codec == CodecUncompressed)
        {
            return compressed.ToArray();
        }

        if (codec == CodecGzip)
        {
            using var input = new MemoryStream(compressed.ToArray(), writable: false);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            var output = new byte[uncompressedSize];
            var total = 0;
            while (total < uncompressedSize)
            {
                var read = gzip.Read(output, total, uncompressedSize - total);
                if (read == 0)
                {
                    break;
                }

                total += read;
            }

            return total == uncompressedSize ? output : output[..total];
        }

        throw new NotSupportedException(
            $"GeoParquet row group uses Parquet compression codec '{MapCodecName(codec)}', which requires a native codec. " +
            "Use GeoParquetVectorPayloadReader.ReadMetadataAsync to inspect metadata or stream raw Parquet via QueryStreamAsync/GetItemsStreamAsync.");
    }

    internal static ParquetPageHeaderInfo ReadPageHeader(ReadOnlySpan<byte> pageSpan)
    {
        var reader = new ThriftCompactReader(pageSpan);
        var pageType = 0;
        var uncompressedSize = 0;
        var compressedSize = 0;
        var numValues = 0;
        var encoding = EncodingPlain;
        var defLevelsLen = 0;
        var repLevelsLen = 0;
        short lastField = 0;

        while (reader.TryReadFieldHeader(ref lastField, out var fieldId, out var fieldType))
        {
            switch (fieldId)
            {
                case 1: pageType = reader.ReadInt32(); break;
                case 2: uncompressedSize = reader.ReadInt32(); break;
                case 3: compressedSize = reader.ReadInt32(); break;
                case 5: (numValues, encoding) = ReadSimplePageHeader(ref reader); break;
                case 7: (numValues, encoding) = ReadSimplePageHeader(ref reader); break;
                case 8: (numValues, encoding, defLevelsLen, repLevelsLen) = ReadDataPageV2Header(ref reader); break;
                default: reader.SkipValue(fieldType); break;
            }
        }

        return new ParquetPageHeaderInfo(pageType, uncompressedSize, compressedSize, numValues, encoding, defLevelsLen, repLevelsLen, reader.Position);
    }

    private static (int NumValues, int Encoding) ReadSimplePageHeader(ref ThriftCompactReader reader)
    {
        var numValues = 0;
        var encoding = EncodingPlain;
        short last = 0;
        while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
        {
            switch (fid)
            {
                case 1: numValues = reader.ReadInt32(); break;
                case 2: encoding = reader.ReadInt32(); break;
                default: reader.SkipValue(ft); break;
            }
        }

        return (numValues, encoding);
    }

    private static (int NumValues, int Encoding, int DefLen, int RepLen) ReadDataPageV2Header(ref ThriftCompactReader reader)
    {
        var numValues = 0;
        var encoding = EncodingPlain;
        var defLen = 0;
        var repLen = 0;
        short last = 0;
        while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
        {
            switch (fid)
            {
                case 1: numValues = reader.ReadInt32(); break;
                case 4: encoding = reader.ReadInt32(); break;
                case 5: defLen = reader.ReadInt32(); break;
                case 6: repLen = reader.ReadInt32(); break;
                default: reader.SkipValue(ft); break;
            }
        }

        return (numValues, encoding, defLen, repLen);
    }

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
        for (var i = 0; i < count; i++)
        {
            int? physicalType = null;
            int? repetitionType = null;
            string? name = null;
            int? convertedType = null;
            short last = 0;
            while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
            {
                switch (fid)
                {
                    case 1: physicalType = reader.ReadInt32(); break;
                    case 3: repetitionType = reader.ReadInt32(); break;
                    case 4: name = reader.ReadString(); break;
                    case 6: convertedType = reader.ReadInt32(); break;
                    default: reader.SkipValue(ft); break;
                }
            }

            if (physicalType.HasValue && !string.IsNullOrWhiteSpace(name))
            {
                columns.Add(new ParquetSchemaColumn
                {
                    Name = name,
                    PhysicalType = MapPhysicalTypeName(physicalType.Value),
                    ConvertedType = convertedType == 0 ? "UTF8" : convertedType?.ToString(CultureInfo.InvariantCulture),
                    IsOptional = repetitionType == 1,
                });
            }
        }
    }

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
}
