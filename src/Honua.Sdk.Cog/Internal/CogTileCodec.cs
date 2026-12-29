// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.IO.Compression;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Models;

namespace Honua.Sdk.Cog.Internal;

internal readonly record struct CogTileDecodeSpec(
    CogMetadata Metadata,
    CogOverviewLevel Level,
    long MaxDecodedBytes = int.MaxValue);

internal static class CogTileCodec
{
    private const int ChunkyPlanarConfig = 1;
    private const int HorizontalPredictor = 2;
    private const int FloatingPointPredictor = 3;
    private const int MaxInitialStreamCapacity = 65_536;

    internal static byte[] DecodeTileBytes(byte[] compressed, CogTileDecodeSpec spec)
    {
        var metadata = spec.Metadata;
        var level = spec.Level;
        if (metadata.PlanarConfiguration != ChunkyPlanarConfig)
        {
            throw new HonuaCogException(
                "unsupported-format",
                $"Direct client-side COG decoding requires chunky (PlanarConfiguration=1) tiles; got {metadata.PlanarConfiguration}.");
        }

        if (metadata.Predictor is not (0 or 1 or HorizontalPredictor or FloatingPointPredictor))
        {
            throw new HonuaCogException(
                "unsupported-format",
                $"Direct client-side COG decoding supports predictors 1, 2, and 3 only; got {metadata.Predictor}.");
        }

        var expected = ComputeExpectedTileBytes(spec);
        var raw = DecompressTile(compressed, metadata.Compression, expected);
        if (metadata.Predictor == HorizontalPredictor)
        {
            UndoHorizontalPredictor(raw, level.TileWidth, metadata);
        }
        else if (metadata.Predictor == FloatingPointPredictor)
        {
            return UndoFloatingPointPredictor(raw, level.TileWidth, metadata);
        }

        return raw;
    }

    internal static byte[] DecodeMaskTileBytes(byte[] compressed, CogMaskLevel mask)
    {
        if (mask.Layout.TileWidth <= 0 || mask.Layout.TileHeight <= 0 || mask.BitsPerSample <= 0)
        {
            throw new HonuaCogException("invalid-metadata", "COG mask tile dimensions must be positive.");
        }

        var rowBits = (Int128)mask.Layout.TileWidth * mask.BitsPerSample;
        var rowBytes = (rowBits + 7) / 8;
        var expected = rowBytes * mask.Layout.TileHeight;
        if (expected <= 0 || expected > int.MaxValue)
        {
            throw new HonuaCogException("byte-limit-exceeded", "Expected decoded COG mask tile size exceeds supported bounds.");
        }

        return DecompressTile(compressed, mask.Compression, (int)expected);
    }

    internal static int ComputeExpectedTileBytes(CogTileDecodeSpec spec)
    {
        var metadata = spec.Metadata;
        var level = spec.Level;
        if (level.TileWidth <= 0 || level.TileHeight <= 0 || metadata.BandCount <= 0)
        {
            throw new HonuaCogException(
                "invalid-metadata",
                $"COG tile dimensions ({level.TileWidth}x{level.TileHeight}x{metadata.BandCount}) must be positive.");
        }

        if (spec.MaxDecodedBytes <= 0)
        {
            throw new HonuaCogException("byte-limit-exceeded", "COG decoded byte limit must be positive.");
        }

        var expected = (Int128)level.TileWidth * level.TileHeight * metadata.BandCount * PixelByteWidth(metadata.PixelType);
        var effectiveLimit = Math.Min(spec.MaxDecodedBytes, int.MaxValue);
        if (expected > effectiveLimit)
        {
            throw new HonuaCogException(
                "byte-limit-exceeded",
                $"Expected decoded COG tile size ({expected} bytes) exceeds limit ({effectiveLimit} bytes).");
        }

        return (int)expected;
    }

    internal static int PixelByteWidth(string pixelType) => pixelType switch
    {
        "uint8" or "int8" => 1,
        "uint16" or "int16" => 2,
        "uint32" or "int32" or "float32" => 4,
        "float64" => 8,
        _ => 8,
    };

    private static byte[] DecompressTile(byte[] compressed, string compression, int expectedBytes)
    {
        var raw = Decompress(compressed, compression, expectedBytes);
        return raw.Length >= expectedBytes
            ? raw
            : throw new HonuaCogException(
                "decoder-failed",
                $"Decoded COG tile is shorter than expected ({raw.Length} < {expectedBytes} bytes).");
    }

    private static byte[] Decompress(byte[] compressed, string compression, int expectedBytes)
    {
        if (string.Equals(compression, "NONE", StringComparison.OrdinalIgnoreCase))
        {
            return (byte[])compressed.Clone();
        }

        if (string.Equals(compression, "DEFLATE", StringComparison.OrdinalIgnoreCase))
        {
            return DecompressStream(compressed, expectedBytes, "DEFLATE", static input => new ZLibStream(input, CompressionMode.Decompress));
        }

        if (string.Equals(compression, "LZW", StringComparison.OrdinalIgnoreCase))
        {
            return TiffLzwDecoder.Decompress(compressed, expectedBytes);
        }

        if (!OperatingSystem.IsBrowser() && string.Equals(compression, "ZSTD", StringComparison.OrdinalIgnoreCase))
        {
            return DecompressStream(compressed, expectedBytes, "ZSTD", static input => new ZstandardStream(input, CompressionMode.Decompress));
        }

        throw new HonuaCogException(
            "unsupported-compression",
            $"Direct managed client decoding supports NONE, DEFLATE, LZW, and ZSTD; '{compression}' requires Honua Server managed tile serving or durable promotion.");
    }

    private static byte[] DecompressStream(byte[] compressed, int maxBytes, string codecName, Func<Stream, Stream> createStream)
    {
        try
        {
            using var input = new MemoryStream(compressed, writable: false);
            using var codec = createStream(input);
            using var output = new MemoryStream(Math.Min(maxBytes, MaxInitialStreamCapacity));
            var buffer = new byte[Math.Min(16_384, Math.Max(1024, maxBytes))];
            long total = 0;
            int read;
            while ((read = codec.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                if (total > maxBytes)
                {
                    throw new HonuaCogException("byte-limit-exceeded", "Decompressed COG tile exceeded expected byte bound.");
                }

                output.Write(buffer, 0, read);
            }

            return output.ToArray();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            throw new HonuaCogException(
                "decoder-failed",
                $"Failed to decompress {codecName} COG tile payload.",
                new HonuaCogErrorDetails { InnerException = ex });
        }
    }

    private readonly record struct PredictorLayout(int TileWidth, int Stride, int SampleBytes);

    private static void UndoHorizontalPredictor(byte[] raw, int tileWidth, CogMetadata metadata)
    {
        var sampleBytes = PixelByteWidth(metadata.PixelType);
        var stride = metadata.BandCount;
        var rowBytes = checked(tileWidth * stride * sampleBytes);
        if (sampleBytes == 1)
        {
            for (var rowStart = 0; rowStart < raw.Length; rowStart += rowBytes)
            {
                var rowEnd = Math.Min(rowStart + rowBytes, raw.Length);
                for (var i = rowStart + stride; i < rowEnd; i++)
                {
                    raw[i] = unchecked((byte)(raw[i] + raw[i - stride]));
                }
            }

            return;
        }

        if (sampleBytes is 2 or 4)
        {
            UndoMultiByteHorizontalPredictor(raw, new PredictorLayout(tileWidth, stride, sampleBytes));
            return;
        }

        throw new HonuaCogException("unsupported-format", $"Horizontal predictor is not supported for {metadata.PixelType}.");
    }

    private static void UndoMultiByteHorizontalPredictor(byte[] raw, PredictorLayout layout)
    {
        var rowBytes = checked(layout.TileWidth * layout.Stride * layout.SampleBytes);
        var stepBytes = checked(layout.Stride * layout.SampleBytes);
        for (var rowStart = 0; rowStart < raw.Length; rowStart += rowBytes)
        {
            var rowEnd = Math.Min(rowStart + rowBytes, raw.Length);
            for (var pos = rowStart + stepBytes; pos + layout.SampleBytes <= rowEnd; pos += layout.SampleBytes)
            {
                if (layout.SampleBytes == 2)
                {
                    var prev = BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(pos - stepBytes, 2));
                    var curr = BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(pos, 2));
                    BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(pos, 2), unchecked((ushort)(curr + prev)));
                }
                else
                {
                    var prev = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(pos - stepBytes, 4));
                    var curr = BinaryPrimitives.ReadUInt32LittleEndian(raw.AsSpan(pos, 4));
                    BinaryPrimitives.WriteUInt32LittleEndian(raw.AsSpan(pos, 4), unchecked(curr + prev));
                }
            }
        }
    }

    private static byte[] UndoFloatingPointPredictor(byte[] raw, int tileWidth, CogMetadata metadata)
    {
        var elemBytes = PixelByteWidth(metadata.PixelType);
        if (elemBytes is not (4 or 8))
        {
            throw new HonuaCogException("unsupported-format", $"Floating-point predictor is only valid for float32/float64, not {metadata.PixelType}.");
        }

        var samplesPerRow = checked(tileWidth * metadata.BandCount);
        var rowBytes = checked(samplesPerRow * elemBytes);
        var result = new byte[raw.Length];
        for (var rowStart = 0; rowStart + rowBytes <= raw.Length; rowStart += rowBytes)
        {
            for (var i = rowStart + metadata.BandCount; i < rowStart + rowBytes; i++)
            {
                raw[i] = unchecked((byte)(raw[i] + raw[i - metadata.BandCount]));
            }

            for (var sample = 0; sample < samplesPerRow; sample++)
            {
                for (var b = 0; b < elemBytes; b++)
                {
                    // TIFF Tech Note 3 stores most-significant bytes first across the row.
                    var srcIdx = rowStart + (b * samplesPerRow) + sample;
                    var dstIdx = rowStart + (sample * elemBytes) + (elemBytes - 1 - b);
                    result[dstIdx] = raw[srcIdx];
                }
            }
        }

        return result;
    }
}
