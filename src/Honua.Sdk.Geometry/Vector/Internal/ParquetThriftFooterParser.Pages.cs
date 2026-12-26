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

        return codec switch
        {
            CodecUncompressed => compressed.Length == uncompressedSize
                ? compressed.ToArray()
                : throw new InvalidDataException($"A Parquet page holds {compressed.Length} bytes instead of {uncompressedSize}."),
            CodecSnappy => SnappyDecoder.Decompress(compressed, uncompressedSize, maxBytes),
            CodecGzip => Decompress(compressed, uncompressedSize, static stream => new GZipStream(stream, CompressionMode.Decompress)),
            CodecZstd when !OperatingSystem.IsBrowser() =>
                Decompress(compressed, uncompressedSize, static stream => new ZstandardStream(stream, CompressionMode.Decompress)),
            _ => throw new NotSupportedException(
                $"GeoParquet row group uses Parquet compression codec '{MapCodecName(codec)}', which is not supported here. " +
                "Use GeoParquetVectorPayloadReader.ReadMetadataAsync to inspect metadata or stream raw Parquet via QueryStreamAsync/GetItemsStreamAsync."),
        };
    }

    private static byte[] Decompress(ReadOnlySpan<byte> compressed, int uncompressedSize, Func<Stream, Stream> createStream)
    {
        using var input = new MemoryStream(compressed.ToArray(), writable: false);
        using var codec = createStream(input);
        var output = new byte[uncompressedSize];
        var total = codec.ReadAtLeast(output, uncompressedSize, throwOnEndOfStream: false);
        return total == uncompressedSize
            ? output
            : throw new InvalidDataException($"A compressed Parquet page holds {total} bytes instead of the {uncompressedSize} bytes that its header states.");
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
