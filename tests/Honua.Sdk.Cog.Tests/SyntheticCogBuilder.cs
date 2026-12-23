// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace Honua.Sdk.Cog.Tests;

internal sealed record SyntheticCogSpec
{
    public int Width { get; init; } = 8;

    public int Height { get; init; } = 8;

    public int TileWidth { get; init; } = 4;

    public int TileHeight { get; init; } = 4;

    public int BandCount { get; init; } = 1;

    public int BitsPerSample { get; init; } = 8;

    public int SampleFormat { get; init; } = 1;

    public ushort Compression { get; init; } = 1;

    public ushort Predictor { get; init; } = 1;

    public ushort Srid { get; init; } = 3857;

    public (double X, double Y) Origin { get; init; } = (100, 200);

    public ushort[]? GeoKeys { get; init; }

    public string? NoData { get; init; }

    public byte[][]? Tiles { get; init; }
}

internal static class SyntheticCogBuilder
{
    internal static byte[] Build(SyntheticCogSpec spec)
    {
        var tileCount = (int)Math.Ceiling((double)spec.Width / spec.TileWidth) *
            (int)Math.Ceiling((double)spec.Height / spec.TileHeight);
        var tiles = spec.Tiles ?? CreateDefaultTiles(spec, tileCount);
        using var outOfLine = new MemoryStream();
        var dataBase = 8 + 2 + ((spec.NoData is null ? 16 : 17) * 12) + 4;
        var entries = BuildIfdEntries(spec, tiles, (outOfLine, dataBase));
        return AssembleTiffFile(entries, outOfLine);
    }

    private static List<IfdEntry> BuildIfdEntries(
        SyntheticCogSpec spec,
        byte[][] tiles,
        (MemoryStream Stream, int DataBase) storage)
    {
        var scaleOffset = AppendData(storage, EncodeDoubles([10.0, 10.0, 0.0]));
        var tieOffset = AppendData(storage, EncodeDoubles([0.0, 0.0, 0.0, spec.Origin.X, spec.Origin.Y, 0.0]));
        var geoKeys = spec.GeoKeys ?? [1, 1, 0, 1, 3072, 0, 1, spec.Srid];
        var geoKeyOffset = AppendData(storage, EncodeUShorts(geoKeys));

        var tileOffsets = new uint[tiles.Length];
        var tileCounts = new uint[tiles.Length];
        for (var i = 0; i < tiles.Length; i++)
        {
            tileOffsets[i] = (uint)(storage.DataBase + storage.Stream.Position);
            var payload = spec.Compression == 8 ? CompressDeflate(tiles[i]) : tiles[i];
            tileCounts[i] = (uint)payload.Length;
            storage.Stream.Write(payload);
        }

        var offsetsField = tiles.Length == 1 ? InlineUInt(tileOffsets[0]) : AppendData(storage, EncodeUInts(tileOffsets));
        var countsField = tiles.Length == 1 ? InlineUInt(tileCounts[0]) : AppendData(storage, EncodeUInts(tileCounts));
        List<IfdEntry> entries =
        [
            new() { Tag = 256, Type = 4, Count = 1, ValueOrOffset = InlineUInt((uint)spec.Width) },
            new() { Tag = 257, Type = 4, Count = 1, ValueOrOffset = InlineUInt((uint)spec.Height) },
            new() { Tag = 258, Type = 3, Count = 1, ValueOrOffset = InlineUShort((ushort)spec.BitsPerSample) },
            new() { Tag = 259, Type = 3, Count = 1, ValueOrOffset = InlineUShort(spec.Compression) },
            new() { Tag = 262, Type = 3, Count = 1, ValueOrOffset = InlineUShort(1) },
            new() { Tag = 277, Type = 3, Count = 1, ValueOrOffset = InlineUShort((ushort)spec.BandCount) },
            new() { Tag = 284, Type = 3, Count = 1, ValueOrOffset = InlineUShort(1) },
            new() { Tag = 317, Type = 3, Count = 1, ValueOrOffset = InlineUShort(spec.Predictor) },
            new() { Tag = 322, Type = 4, Count = 1, ValueOrOffset = InlineUInt((uint)spec.TileWidth) },
            new() { Tag = 323, Type = 4, Count = 1, ValueOrOffset = InlineUInt((uint)spec.TileHeight) },
            new() { Tag = 324, Type = 4, Count = (uint)tiles.Length, ValueOrOffset = offsetsField },
            new() { Tag = 325, Type = 4, Count = (uint)tiles.Length, ValueOrOffset = countsField },
            new() { Tag = 339, Type = 3, Count = 1, ValueOrOffset = InlineUShort((ushort)spec.SampleFormat) },
            new() { Tag = 33550, Type = 12, Count = 3, ValueOrOffset = scaleOffset },
            new() { Tag = 33922, Type = 12, Count = 6, ValueOrOffset = tieOffset },
            new() { Tag = 34735, Type = 3, Count = (uint)geoKeys.Length, ValueOrOffset = geoKeyOffset },
        ];
        if (spec.NoData is { } noData)
        {
            var text = Encoding.ASCII.GetBytes(noData.PadRight(4) + '\0');
            entries.Add(new() { Tag = 42113, Type = 2, Count = (uint)text.Length, ValueOrOffset = AppendData(storage, text) });
        }

        return entries;
    }

    private static byte[] AssembleTiffFile(List<IfdEntry> entries, MemoryStream outOfLine)
    {
        using var file = new MemoryStream();
        file.Write([(byte)'I', (byte)'I']);
        WriteUShort(file, 42);
        WriteUInt(file, 8);
        WriteUShort(file, (ushort)entries.Count);
        foreach (var e in entries)
        {
            WriteUShort(file, e.Tag);
            WriteUShort(file, e.Type);
            WriteUInt(file, e.Count);
            file.Write(e.ValueOrOffset);
        }

        WriteUInt(file, 0);
        outOfLine.Position = 0;
        outOfLine.CopyTo(file);
        return file.ToArray();
    }

    private static byte[] AppendData((MemoryStream Stream, int DataBase) storage, byte[] bytes)
    {
        var offset = (uint)(storage.DataBase + storage.Stream.Position);
        storage.Stream.Write(bytes);
        return InlineUInt(offset);
    }

    private static byte[] InlineUShort(ushort value)
    {
        var raw = new byte[4];
        BinaryPrimitives.WriteUInt16LittleEndian(raw, value);
        return raw;
    }

    private static byte[] InlineUInt(uint value)
    {
        var raw = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(raw, value);
        return raw;
    }

    internal static byte[] ApplyHorizontalPredictorByte(byte[] raw, int tileWidth)
    {
        var encoded = (byte[])raw.Clone();
        for (var row = 0; row < encoded.Length; row += tileWidth)
        {
            for (var x = tileWidth - 1; x >= 1; x--)
            {
                encoded[row + x] = unchecked((byte)(encoded[row + x] - encoded[row + x - 1]));
            }
        }

        return encoded;
    }

    internal static byte[] ApplyFloatingPointPredictor(float[] values, int tileWidth)
    {
        var tileHeight = values.Length / tileWidth;
        var encoded = new byte[values.Length * 4];
        var floatBytes = new byte[4];
        for (var y = 0; y < tileHeight; y++)
        {
            var rowOut = new byte[tileWidth * 4];
            for (var x = 0; x < tileWidth; x++)
            {
                BinaryPrimitives.WriteSingleLittleEndian(floatBytes, values[(y * tileWidth) + x]);
                for (var b = 0; b < 4; b++)
                {
                    rowOut[(b * tileWidth) + x] = floatBytes[3 - b];
                }
            }

            for (var i = rowOut.Length - 1; i >= 1; i--)
            {
                rowOut[i] = unchecked((byte)(rowOut[i] - rowOut[i - 1]));
            }

            Buffer.BlockCopy(rowOut, 0, encoded, y * tileWidth * 4, rowOut.Length);
        }

        return encoded;
    }

    private static byte[][] CreateDefaultTiles(SyntheticCogSpec spec, int tileCount)
    {
        var bytesPerSample = spec.BitsPerSample / 8;
        var tileBytes = spec.TileWidth * spec.TileHeight * spec.BandCount * bytesPerSample;
        var result = new byte[tileCount][];
        for (var t = 0; t < tileCount; t++)
        {
            var tile = new byte[tileBytes];
            for (var i = 0; i < tileBytes; i++)
            {
                tile[i] = (byte)(((t + 1) * 10) + (i % 10));
            }

            result[t] = tile;
        }

        return result;
    }

    private static byte[] CompressDeflate(byte[] raw)
    {
        using var ms = new MemoryStream();
        using (var zlib = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(raw);
        }

        return ms.ToArray();
    }

    private static byte[] EncodeDoubles(double[] values)
    {
        var buf = new byte[values.Length * 8];
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(buf.AsSpan(i * 8, 8), values[i]);
        }

        return buf;
    }

    private static byte[] EncodeUShorts(ushort[] values)
    {
        var buf = new byte[values.Length * 2];
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(i * 2, 2), values[i]);
        }

        return buf;
    }

    private static byte[] EncodeUInts(uint[] values)
    {
        var buf = new byte[values.Length * 4];
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(i * 4, 4), values[i]);
        }

        return buf;
    }

    private static void WriteUShort(Stream s, ushort v)
    {
        Span<byte> b = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(b, v);
        s.Write(b);
    }

    private static void WriteUInt(Stream s, uint v)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, v);
        s.Write(b);
    }

    private readonly record struct IfdEntry
    {
        public required ushort Tag { get; init; }

        public required ushort Type { get; init; }

        public required uint Count { get; init; }

        public required byte[] ValueOrOffset { get; init; }
    }
}

internal sealed class RangeCogHttpHandler : HttpMessageHandler
{
    private readonly byte[] _data;
    private readonly string _etag;

    public RangeCogHttpHandler(byte[] data, string etag = "\"cog-v1\"")
    {
        _data = data;
        _etag = etag;
    }

    public List<RangeHeaderValue?> ObservedRanges { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        => Task.FromResult(BuildRangeResponse(request));

    private HttpResponseMessage BuildRangeResponse(HttpRequestMessage request)
    {
        ObservedRanges.Add(request.Headers.Range);
        var item = request.Headers.Range?.Ranges.FirstOrDefault();
        if (item is null || item.From is not { } from)
        {
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(_data),
            };
        }

        var start = Math.Min(from, _data.Length - 1);
        var end = Math.Min(item.To ?? (_data.Length - 1), _data.Length - 1);
        var length = (int)(end - start + 1);
        var slice = new byte[length];
        Buffer.BlockCopy(_data, (int)start, slice, 0, length);

        var content = new ByteArrayContent(slice);
        content.Headers.ContentRange = new ContentRangeHeaderValue(start, end, _data.Length);
        return new HttpResponseMessage(HttpStatusCode.PartialContent)
        {
            Content = content,
            Headers = { ETag = EntityTagHeaderValue.Parse(_etag) },
        };
    }
}
