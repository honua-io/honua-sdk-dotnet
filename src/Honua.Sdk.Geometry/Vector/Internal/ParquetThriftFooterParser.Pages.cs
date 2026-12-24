// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.IO.Compression;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static partial class ParquetThriftFooterParser
{
    internal static byte[] DecompressPage(ReadOnlySpan<byte> compressed, int codec, int uncompressedSize, int maxBytes)
    {
        if (uncompressedSize < 0 || uncompressedSize > maxBytes)
        {
            throw new InvalidDataException($"A Parquet page of {uncompressedSize} bytes is larger than the limit of {maxBytes} bytes. Raise {nameof(VectorPayloadReadOptions)}.{nameof(VectorPayloadReadOptions.MaxPayloadBytes)}, or MaxResponseBytes of the client that read the file.");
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
        var isCompressed = true;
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
                case 8: (numValues, encoding, defLevelsLen, repLevelsLen, isCompressed) = ReadDataPageV2Header(ref reader); break;
                default: reader.SkipValue(fieldType); break;
            }
        }

        return new ParquetPageHeaderInfo(
            pageType,
            uncompressedSize,
            compressedSize,
            numValues,
            encoding,
            defLevelsLen,
            repLevelsLen,
            reader.Position)
        {
            IsCompressed = isCompressed,
        };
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

    private static (int NumValues, int Encoding, int DefLen, int RepLen, bool IsCompressed) ReadDataPageV2Header(ref ThriftCompactReader reader)
    {
        var numValues = 0;
        var encoding = EncodingPlain;
        var defLen = 0;
        var repLen = 0;
        var isCompressed = true;
        short last = 0;
        while (reader.TryReadFieldHeader(ref last, out var fid, out var ft))
        {
            switch (fid)
            {
                case 1: numValues = reader.ReadInt32(); break;
                case 4: encoding = reader.ReadInt32(); break;
                case 5: defLen = reader.ReadInt32(); break;
                case 6: repLen = reader.ReadInt32(); break;
                case 7: isCompressed = ft == 1; break;
                default: reader.SkipValue(ft); break;
            }
        }

        return (numValues, encoding, defLen, repLen, isCompressed);
    }
}
