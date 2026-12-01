// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.IO.Compression;

namespace Honua.Sdk.Coverages.Terrain;

/// <summary>AOT-safe elevation encoding/decoding helpers for Terrain-RGB pixels and Quantized-Mesh headers.</summary>
public static class TerrainElevationDecoder
{
    /// <summary>Byte length of the fixed Cesium <c>quantized-mesh-1.0</c> tile header.</summary>
    public const int QuantizedMeshHeaderSize = 88;

    /// <summary>Elevation sentinel in meters represented by Terrain-RGB <c>[0, 0, 0]</c>.</summary>
    public const double TerrainRgbNoDataSentinelMeters = -10000.0;

    /// <summary>Decodes an elevation value in meters from a Mapbox Terrain-RGB pixel.</summary>
    public static double DecodeTerrainRgbElevation(byte red, byte green, byte blue)
        => TerrainRgbNoDataSentinelMeters + (((red * 65536.0) + (green * 256.0) + blue) * 0.1);

    /// <summary>Returns <c>true</c> when a Terrain-RGB pixel matches the <c>[0, 0, 0]</c> no-data sentinel.</summary>
    public static bool IsTerrainRgbNoData(byte red, byte green, byte blue)
        => red == 0 && green == 0 && blue == 0;

    /// <summary>Encodes an elevation value in meters into a Mapbox Terrain-RGB triplet.</summary>
    public static (byte Red, byte Green, byte Blue) EncodeTerrainRgbElevation(double elevationMeters)
    {
        var scaled = Math.Round((elevationMeters - TerrainRgbNoDataSentinelMeters) * 10.0, MidpointRounding.AwayFromZero);
        var clamped = (int)Math.Clamp(scaled, 0.0, 16_777_215.0);
        var red = (byte)((clamped >> 16) & 0xFF);
        var green = (byte)((clamped >> 8) & 0xFF);
        var blue = (byte)(clamped & 0xFF);
        return (red, green, blue);
    }

    /// <summary>Reads the 88-byte <c>quantized-mesh-1.0</c> header from a raw or gzip-compressed tile payload.</summary>
    public static QuantizedMeshHeader ReadQuantizedMeshHeader(ReadOnlySpan<byte> payload)
    {
        if (payload.Length >= 2 && payload[0] == 0x1F && payload[1] == 0x8B)
        {
            Span<byte> headerBytes = stackalloc byte[QuantizedMeshHeaderSize];
            DecompressHeader(payload, headerBytes);
            return ParseHeader(headerBytes);
        }

        if (payload.Length < QuantizedMeshHeaderSize)
        {
            throw new InvalidDataException(
                $"Quantized-Mesh payload is too short ({payload.Length} bytes); expected at least {QuantizedMeshHeaderSize} bytes.");
        }

        return ParseHeader(payload[..QuantizedMeshHeaderSize]);
    }

    private static void DecompressHeader(ReadOnlySpan<byte> compressed, Span<byte> destination)
    {
        using var input = new MemoryStream(compressed.ToArray(), writable: false);
        using var gzip = new GZipStream(input, CompressionMode.Decompress, leaveOpen: false);
        var offset = 0;
        while (offset < destination.Length)
        {
            var read = gzip.Read(destination[offset..]);
            if (read == 0)
            {
                throw new InvalidDataException(
                    $"Decompressed Quantized-Mesh payload is too short ({offset} bytes); expected at least {QuantizedMeshHeaderSize} bytes.");
            }

            offset += read;
        }
    }

    private static QuantizedMeshHeader ParseHeader(ReadOnlySpan<byte> header)
        => new()
        {
            CenterX = BinaryPrimitives.ReadDoubleLittleEndian(header[0..8]),
            CenterY = BinaryPrimitives.ReadDoubleLittleEndian(header[8..16]),
            CenterZ = BinaryPrimitives.ReadDoubleLittleEndian(header[16..24]),
            MinimumHeight = BinaryPrimitives.ReadSingleLittleEndian(header[24..28]),
            MaximumHeight = BinaryPrimitives.ReadSingleLittleEndian(header[28..32]),
            BoundingSphereCenterX = BinaryPrimitives.ReadDoubleLittleEndian(header[32..40]),
            BoundingSphereCenterY = BinaryPrimitives.ReadDoubleLittleEndian(header[40..48]),
            BoundingSphereCenterZ = BinaryPrimitives.ReadDoubleLittleEndian(header[48..56]),
            BoundingSphereRadius = BinaryPrimitives.ReadDoubleLittleEndian(header[56..64]),
            HorizonOcclusionPointX = BinaryPrimitives.ReadDoubleLittleEndian(header[64..72]),
            HorizonOcclusionPointY = BinaryPrimitives.ReadDoubleLittleEndian(header[72..80]),
            HorizonOcclusionPointZ = BinaryPrimitives.ReadDoubleLittleEndian(header[80..88]),
        };
}
