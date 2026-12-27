// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Text.Json;
using Honua.Sdk.Cog.Exceptions;

namespace Honua.Sdk.Cog.Zarr.Internal;

// Undoes the codecs of a stored chunk, last one first, or refuses the chunk when one of them cannot be undone.
internal static class ZarrChunkDecoder
{
    internal const string UnsupportedCodecErrorCode = "ZARR_CODEC_UNSUPPORTED";

    public static (byte[] Payload, bool Decoded) Decode(byte[] stored, ZarrArrayMetadata metadata, int maxBytes)
    {
        var codecs = CodecsOf(metadata);
        for (var index = 0; index < codecs.Count; index++)
        {
            RequireDecodable(metadata, codecs[index], index);
        }

        var payload = codecs.Reverse().Aggregate(stored, (bytes, codec) => Undo(codec, bytes, maxBytes));
        RequireWholeChunk(metadata, payload.Length);
        return (payload, !ReferenceEquals(payload, stored));
    }

    // The stream decoders end without an error when their input is cut short.
    private static void RequireWholeChunk(ZarrArrayMetadata metadata, int length)
    {
        if (!HasKnownShape(metadata) || ZarrDataType.ElementSize(metadata) is not { } elementSize)
        {
            return;
        }

        var expected = metadata.Chunks.Aggregate((BigInteger)elementSize, static (size, extent) => size * extent);
        if (length != expected)
        {
            throw new InvalidDataException($"The chunk decodes to {length} bytes, but its shape and data type need {expected}.");
        }
    }

    // An array without dimensions has one chunk that holds one element.
    private static bool HasKnownShape(ZarrArrayMetadata metadata)
        => metadata.Chunks.Count > 0
            || (metadata.RawMetadata.ValueKind == JsonValueKind.Object
                && metadata.RawMetadata.TryGetProperty("shape", out var shape)
                && shape.ValueKind == JsonValueKind.Array
                && shape.GetArrayLength() == 0);

    // Metadata that a caller builds may name only the compressor.
    private static IReadOnlyList<string> CodecsOf(ZarrArrayMetadata metadata)
        => metadata.Compressor is not { } compressor || metadata.Codecs.Contains(compressor)
            ? metadata.Codecs
            : [.. metadata.Codecs, compressor];

    private static void RequireDecodable(ZarrArrayMetadata metadata, string codec, int index)
    {
        var obstacle = metadata.Format == ZarrFormatVersion.V2
            ? ObstacleInVersion2(codec)
            : ObstacleInVersion3(metadata, codec, index);
        if (obstacle is not null)
        {
            throw new HonuaCogException(
                UnsupportedCodecErrorCode,
                $"The Zarr chunk uses {obstacle}, which this client cannot decode. " +
                $"Set {nameof(ZarrChunkRequest)}.{nameof(ZarrChunkRequest.Decompress)} to false to get the stored bytes.");
        }
    }

    private static string? ObstacleInVersion2(string codec) => codec switch
    {
        "gzip" or "zlib" => null,
        "zstd" => ZstandardObstacle(),
        _ => $"the codec '{codec}'",
    };

    private static string? ObstacleInVersion3(ZarrArrayMetadata metadata, string codec, int index) => codec switch
    {
        "gzip" or "zlib" or "crc32c" => null,
        "zstd" => ZstandardObstacle(),
        "bytes" => ZarrDataType.ElementSize(metadata) != 1 && IsBigEndian(ConfigurationOf(metadata, index)) ? "the codec 'bytes' with big-endian order" : null,
        "transpose" => KeepsAxisOrder(ConfigurationOf(metadata, index)) ? null : "the codec 'transpose'",
        _ => $"the codec '{codec}'",
    };

    private static string? ZstandardObstacle()
        => OperatingSystem.IsBrowser() ? "the codec 'zstd' in a browser" : null;

    private static JsonElement ConfigurationOf(ZarrArrayMetadata metadata, int index)
        => metadata.RawMetadata.ValueKind == JsonValueKind.Object
            && metadata.RawMetadata.TryGetProperty("codecs", out var codecs)
            && codecs.ValueKind == JsonValueKind.Array
            && index < codecs.GetArrayLength()
            && codecs[index].ValueKind == JsonValueKind.Object
            && codecs[index].TryGetProperty("configuration", out var configuration)
                ? configuration
                : default;

    private static bool IsBigEndian(JsonElement configuration)
        => configuration.ValueKind == JsonValueKind.Object
            && configuration.TryGetProperty("endian", out var endian)
            && endian.ValueKind == JsonValueKind.String
            && endian.ValueEquals("big");

    private static bool KeepsAxisOrder(JsonElement configuration)
        => configuration.ValueKind == JsonValueKind.Object
            && configuration.TryGetProperty("order", out var order)
            && order.ValueKind == JsonValueKind.Array
            && order.EnumerateArray().Select((axis, position) =>
                axis.ValueKind == JsonValueKind.Number && axis.TryGetInt32(out var source) && source == position).All(kept => kept);

    private static byte[] Undo(string codec, byte[] encoded, int maxBytes) => codec switch
    {
        "gzip" => Decompress(encoded, maxBytes, static stream => new GZipStream(stream, CompressionMode.Decompress)),
        "zlib" => Decompress(encoded, maxBytes, static stream => new ZLibStream(stream, CompressionMode.Decompress)),
        "zstd" => Decompress(encoded, maxBytes, static stream => new ZstandardStream(stream, CompressionMode.Decompress)),
        "crc32c" => RemoveChecksum(encoded),
        _ => encoded,
    };

    private static byte[] RemoveChecksum(byte[] encoded)
    {
        var length = encoded.Length - sizeof(uint);
        if (length < 0)
        {
            throw new InvalidDataException("The chunk is too short to hold its crc32c checksum.");
        }

        var remainder = uint.MaxValue;
        foreach (var value in encoded.AsSpan(0, length))
        {
            remainder = BitOperations.Crc32C(remainder, value);
        }

        return ~remainder == BinaryPrimitives.ReadUInt32LittleEndian(encoded.AsSpan(length))
            ? encoded[..length]
            : throw new InvalidDataException("The chunk does not match its crc32c checksum.");
    }

    private static byte[] Decompress(byte[] data, int maxBytes, Func<Stream, Stream> createStream)
    {
        try
        {
            using var input = new MemoryStream(data, writable: false);
            using var codec = createStream(input);
            using var output = new MemoryStream();
            var buffer = new byte[8192];
            int read;
            while ((read = codec.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (read > maxBytes - output.Length)
                {
                    throw new InvalidDataException($"Decompressed Zarr chunk exceeds maximum allowed size of {maxBytes} bytes.");
                }

                output.Write(buffer, 0, read);
            }

            return output.ToArray();
        }
        catch (IOException ex)
        {
            throw new InvalidDataException("Failed to decompress Zarr chunk payload.", ex);
        }
    }
}
