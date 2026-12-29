// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.IO.Compression;

namespace Honua.Sdk.Cog.PmTiles.Internal;

internal static class PmTilesBinaryCodec
{
    internal const int HeaderSize = 127;
    internal const byte SpecVersion = 3;
    internal const int InitialHeaderFetchBytes = 16384;
    private const double E7Scale = 10_000_000.0;
    private static ReadOnlySpan<byte> MagicBytes => "PMTiles"u8;

    internal static PmTilesHeader ParseHeader(ReadOnlySpan<byte> buffer)
    {
        if (buffer.Length < HeaderSize)
        {
            throw new InvalidDataException($"PMTiles header requires {HeaderSize} bytes, received {buffer.Length}.");
        }

        if (!buffer[..7].SequenceEqual(MagicBytes))
        {
            throw new InvalidDataException("Invalid PMTiles magic bytes.");
        }

        if (buffer[7] != SpecVersion)
        {
            throw new InvalidDataException($"Unsupported PMTiles version: {buffer[7]}.");
        }

        return new PmTilesHeader
        {
            SpecVersion = buffer[7],
            RootDirectoryOffset = BinaryPrimitives.ReadUInt64LittleEndian(buffer[8..]),
            RootDirectoryLength = BinaryPrimitives.ReadUInt64LittleEndian(buffer[16..]),
            JsonMetadataOffset = BinaryPrimitives.ReadUInt64LittleEndian(buffer[24..]),
            JsonMetadataLength = BinaryPrimitives.ReadUInt64LittleEndian(buffer[32..]),
            LeafDirectoryOffset = BinaryPrimitives.ReadUInt64LittleEndian(buffer[40..]),
            LeafDirectoryLength = BinaryPrimitives.ReadUInt64LittleEndian(buffer[48..]),
            TileDataOffset = BinaryPrimitives.ReadUInt64LittleEndian(buffer[56..]),
            TileDataLength = BinaryPrimitives.ReadUInt64LittleEndian(buffer[64..]),
            AddressedTilesCount = BinaryPrimitives.ReadUInt64LittleEndian(buffer[72..]),
            TileEntriesCount = BinaryPrimitives.ReadUInt64LittleEndian(buffer[80..]),
            TileContentsCount = BinaryPrimitives.ReadUInt64LittleEndian(buffer[88..]),
            Clustered = buffer[96] == 1,
            InternalCompression = (PmTilesCompression)buffer[97],
            TileCompression = (PmTilesCompression)buffer[98],
            TileType = (PmTilesTileType)buffer[99],
            MinZoom = buffer[100],
            MaxZoom = buffer[101],
            MinLongitude = BinaryPrimitives.ReadInt32LittleEndian(buffer[102..]) / E7Scale,
            MinLatitude = BinaryPrimitives.ReadInt32LittleEndian(buffer[106..]) / E7Scale,
            MaxLongitude = BinaryPrimitives.ReadInt32LittleEndian(buffer[110..]) / E7Scale,
            MaxLatitude = BinaryPrimitives.ReadInt32LittleEndian(buffer[114..]) / E7Scale,
            CenterZoom = buffer[118],
            CenterLongitude = BinaryPrimitives.ReadInt32LittleEndian(buffer[119..]) / E7Scale,
            CenterLatitude = BinaryPrimitives.ReadInt32LittleEndian(buffer[123..]) / E7Scale,
        };
    }

    internal static PmTilesDirectoryEntry[] DeserializeDirectory(
        byte[] rawBytes,
        PmTilesCompression compression,
        int maxDecompressedBytes)
    {
        var data = DecompressPayload(rawBytes, compression, maxDecompressedBytes);
        var span = data.AsSpan();
        var offset = 0;

        var countValue = ReadVarint(span, ref offset);
        if (countValue > (ulong)(maxDecompressedBytes / 4))
        {
            throw new InvalidDataException($"PMTiles directory entry count {countValue} exceeds safe bounds.");
        }

        var count = (int)countValue;
        var columns = new DirectoryColumns(
            ReadDeltaTileIds(span, ref offset, count),
            ReadUInt32Array(span, ref offset, count),
            ReadUInt32Array(span, ref offset, count));
        return AssembleEntries(span, ref offset, columns);
    }

    internal static PmTilesDirectoryEntry? FindEntry(
        IReadOnlyList<PmTilesDirectoryEntry> entries,
        ulong tileId)
    {
        var low = 0;
        var high = entries.Count - 1;
        while (low <= high)
        {
            var mid = low + ((high - low) / 2);
            var current = entries[mid];
            if (tileId < current.TileId)
            {
                high = mid - 1;
            }
            else if (tileId > current.TileId)
            {
                low = mid + 1;
            }
            else
            {
                return current;
            }
        }

        if (high < 0)
        {
            return null;
        }

        var candidate = entries[high];
        if (candidate.RunLength == 0)
        {
            return candidate;
        }

        return tileId >= candidate.TileId && tileId - candidate.TileId < candidate.RunLength ? candidate : null;
    }

    internal static byte[] DecompressPayload(
        byte[] data,
        PmTilesCompression compression,
        int maxDecompressedBytes)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxDecompressedBytes, 1);

        return compression switch
        {
            PmTilesCompression.None or PmTilesCompression.Unknown => EnsureBounded(data, maxDecompressedBytes),
            PmTilesCompression.Gzip => DecompressStream(data, maxDecompressedBytes, static s => new GZipStream(s, CompressionMode.Decompress)),
            PmTilesCompression.Brotli => DecompressStream(data, maxDecompressedBytes, static s => new BrotliStream(s, CompressionMode.Decompress)),
            _ => throw new NotSupportedException($"PMTiles compression '{compression}' is not supported by the pure .NET reader."),
        };
    }

    internal static ulong XyzToTileId(int z, int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(z);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(z, 26);

        if (z == 0)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(x, 0);
            ArgumentOutOfRangeException.ThrowIfNotEqual(y, 0);
            return 0;
        }

        var n = 1 << z;
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, n);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, n);

        ulong offset = 0;
        for (var i = 0; i < z; i++)
        {
            offset += 1UL << (2 * i);
        }

        return offset + (ulong)XYToHilbert(n, x, y);
    }

    internal static string MapContentType(PmTilesTileType tileType) => tileType switch
    {
        PmTilesTileType.Mvt => "application/vnd.mapbox-vector-tile",
        PmTilesTileType.Png => "image/png",
        PmTilesTileType.Jpeg => "image/jpeg",
        PmTilesTileType.Webp => "image/webp",
        PmTilesTileType.Avif => "image/avif",
        _ => "application/octet-stream",
    };

    private static ulong[] ReadDeltaTileIds(ReadOnlySpan<byte> span, ref int offset, int count)
    {
        var tileIds = new ulong[count];
        ulong last = 0;
        for (var i = 0; i < count; i++)
        {
            last += ReadVarint(span, ref offset);
            tileIds[i] = last;
        }

        return tileIds;
    }

    private static uint[] ReadUInt32Array(ReadOnlySpan<byte> span, ref int offset, int count)
    {
        var values = new uint[count];
        for (var i = 0; i < count; i++)
        {
            var value = ReadVarint(span, ref offset);
            if (value > uint.MaxValue)
            {
                throw new InvalidDataException("PMTiles directory field exceeds 32-bit unsigned integer range.");
            }

            values[i] = (uint)value;
        }

        return values;
    }

    private static PmTilesDirectoryEntry[] AssembleEntries(
        ReadOnlySpan<byte> span,
        ref int offset,
        DirectoryColumns columns)
    {
        var count = columns.TileIds.Length;
        var entries = new PmTilesDirectoryEntry[count];
        for (var i = 0; i < count; i++)
        {
            var rawOffset = ReadVarint(span, ref offset);
            if (rawOffset == 0 && i == 0)
            {
                throw new InvalidDataException("PMTiles directory entry 0 cannot use contiguous offset encoding.");
            }

            var entryOffset = rawOffset == 0
                ? checked(entries[i - 1].Offset + entries[i - 1].Length)
                : rawOffset - 1;
            entries[i] = new PmTilesDirectoryEntry(columns.TileIds[i], entryOffset, columns.Lengths[i], columns.RunLengths[i]);
        }

        return entries;
    }

    private static ulong ReadVarint(ReadOnlySpan<byte> span, ref int offset)
    {
        ulong result = 0;
        var shift = 0;
        while (offset < span.Length)
        {
            var current = span[offset++];
            result |= (ulong)(current & 0x7F) << shift;
            if ((current & 0x80) == 0)
            {
                return result;
            }

            shift += 7;
            if (shift >= 64)
            {
                throw new InvalidDataException("PMTiles varint exceeds 64 bits.");
            }
        }

        throw new InvalidDataException("Unexpected end of PMTiles directory buffer while reading varint.");
    }

    private static byte[] EnsureBounded(byte[] data, int maxBytes)
    {
        if (data.Length > maxBytes)
        {
            throw new InvalidDataException($"PMTiles payload exceeds maximum allowed size of {maxBytes} bytes.");
        }

        return data;
    }

    private static byte[] DecompressStream(byte[] data, int maxBytes, Func<Stream, Stream> createStream)
    {
        using var input = new MemoryStream(data, writable: false);
        using var codec = createStream(input);
        using var output = new MemoryStream();
        var buffer = new byte[8192];
        var total = 0;
        int read;
        while ((read = codec.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (read > maxBytes - total)
            {
                throw new InvalidDataException($"Decompressed PMTiles payload exceeds maximum allowed size of {maxBytes} bytes.");
            }

            total += read;
            output.Write(buffer, 0, read);
        }

        return output.ToArray();
    }

    private static long XYToHilbert(int n, int x, int y)
    {
        long d = 0;
        var tx = x;
        var ty = y;
        for (var s = n / 2; s > 0; s /= 2)
        {
            var quadrant = new HilbertQuadrant((tx & s) > 0 ? 1 : 0, (ty & s) > 0 ? 1 : 0);
            d += (long)s * s * ((3 * quadrant.Rx) ^ quadrant.Ry);
            (tx, ty) = Rotate(s, tx, ty, quadrant);
        }

        return d;
    }

    private static (int X, int Y) Rotate(int n, int x, int y, HilbertQuadrant quadrant)
    {
        if (quadrant.Ry != 0)
        {
            return (x, y);
        }

        if (quadrant.Rx == 1)
        {
            x = n - 1 - x;
            y = n - 1 - y;
        }

        return (y, x);
    }

    private readonly record struct DirectoryColumns(ulong[] TileIds, uint[] RunLengths, uint[] Lengths);

    private readonly record struct HilbertQuadrant(int Rx, int Ry);
}
