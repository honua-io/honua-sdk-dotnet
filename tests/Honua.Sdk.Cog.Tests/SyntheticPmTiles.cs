// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Text;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.PmTiles.Internal;

namespace Honua.Sdk.Cog.Tests;

internal static class SyntheticPmTiles
{
    internal static byte[] Build(byte maxZoom, PmTilesTileRequest address, ReadOnlySpan<byte> tile, string metadata = "{}")
    {
        var tileId = PmTilesBinaryCodec.XyzToTileId(address.Z, address.X, address.Y);
        byte[] directory = [1, .. Varint(tileId), 1, .. Varint((ulong)tile.Length), 1];
        var json = Encoding.UTF8.GetBytes(metadata);
        ulong[] sections = [PmTilesBinaryCodec.HeaderSize, (ulong)directory.Length, (ulong)json.Length, (ulong)tile.Length];

        var header = new byte[PmTilesBinaryCodec.HeaderSize];
        "PMTiles"u8.CopyTo(header);
        header[7] = 3;
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(8), sections[0]);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(16), sections[1]);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(24), sections[0] + sections[1]);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(32), sections[2]);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(56), sections[0] + sections[1] + sections[2]);
        BinaryPrimitives.WriteUInt64LittleEndian(header.AsSpan(64), sections[3]);
        header[97] = (byte)PmTilesCompression.None;
        header[98] = (byte)PmTilesCompression.None;
        header[99] = (byte)PmTilesTileType.Mvt;
        header[101] = maxZoom;
        return [.. header, .. directory, .. json, .. tile];
    }

    private static List<byte> Varint(ulong value)
    {
        var bytes = new List<byte>();
        for (; value >= 0x80; value >>= 7)
        {
            bytes.Add((byte)(value | 0x80));
        }

        bytes.Add((byte)value);
        return bytes;
    }
}
