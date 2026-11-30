// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Models;

namespace Honua.Sdk.Cog.Internal;

internal enum ByteOrder
{
    LittleEndian = 0,
    BigEndian = 1
}

internal sealed record TiffHeader
{
    public required ByteOrder Order { get; init; }

    public bool IsBigTiff { get; init; }

    public required long FirstIfdOffset { get; init; }
}

internal sealed record TiffTagValue(long[]? Integers, double[]? Doubles, string? Text);

internal readonly ref struct TiffIfdEntry
{
    public int Tag { get; init; }

    public ushort FieldType { get; init; }

    public long Count { get; init; }

    public ReadOnlySpan<byte> RawValue { get; init; }
}

internal static class CogTiffParser
{
    private const ushort MagicClassic = 42;
    private const ushort MagicBigTiff = 43;

    internal static TiffHeader ParseHeader(ReadOnlySpan<byte> buf)
    {
        if (buf.Length < 8)
        {
            throw new HonuaCogException("invalid-metadata", "COG header buffer is shorter than 8 bytes.");
        }

        var order = (buf[0], buf[1]) switch
        {
            ((byte)'I', (byte)'I') => ByteOrder.LittleEndian,
            ((byte)'M', (byte)'M') => ByteOrder.BigEndian,
            _ => throw new HonuaCogException("unsupported-format", "Asset is not a valid TIFF/GeoTIFF file."),
        };

        var magic = CogTiffGeoMetadata.ReadUInt16(buf[2..4], order);
        if (magic == MagicClassic)
        {
            return new TiffHeader { Order = order, IsBigTiff = false, FirstIfdOffset = CogTiffGeoMetadata.ReadUInt32(buf[4..8], order) };
        }

        if (magic == MagicBigTiff)
        {
            if (buf.Length < 16)
            {
                throw new HonuaCogException("invalid-metadata", "BigTIFF header buffer is shorter than 16 bytes.");
            }

            return new TiffHeader { Order = order, IsBigTiff = true, FirstIfdOffset = (long)CogTiffGeoMetadata.ReadUInt64(buf[8..16], order) };
        }

        throw new HonuaCogException("unsupported-format", $"Unsupported TIFF magic number: {magic}.");
    }

    internal static long? RequiredHeaderExtent(ReadOnlySpan<byte> buf)
    {
        var header = ParseHeader(buf);
        var offset = header.FirstIfdOffset;
        var seen = new HashSet<long>();
        long? maxNeeded = null;

        while (offset > 0 && seen.Add(offset))
        {
            var (_, nextIfd, needed) = ParseSingleIfd(buf, header, offset);
            if (needed is { } n)
            {
                maxNeeded = maxNeeded is { } existing ? Math.Max(existing, n) : n;
            }

            if (nextIfd > buf.Length)
            {
                var nextNeeded = nextIfd + 4096;
                maxNeeded = maxNeeded is { } existing ? Math.Max(existing, nextNeeded) : nextNeeded;
                break;
            }

            offset = nextIfd;
        }

        return maxNeeded;
    }

    internal static CogMetadata ParseIfdChain(ReadOnlySpan<byte> buf, long? sizeBytes, string? etag)
    {
        var header = ParseHeader(buf);
        var ifds = CollectIfds(buf, header);
        var primary = ifds[0];
        var width = CogTiffGeoMetadata.FirstInt(primary, CogTiffGeoMetadata.TagImageWidth, 0);
        var height = CogTiffGeoMetadata.FirstInt(primary, CogTiffGeoMetadata.TagImageLength, 0);
        var tileWidth = CogTiffGeoMetadata.FirstInt(primary, CogTiffGeoMetadata.TagTileWidth, 0);
        var tileHeight = CogTiffGeoMetadata.FirstInt(primary, CogTiffGeoMetadata.TagTileLength, 0);
        if (width <= 0 || height <= 0 || tileWidth <= 0 || tileHeight <= 0)
        {
            throw new HonuaCogException("unsupported-format", "Source GeoTIFF is not internally tiled (missing tile dimensions).");
        }

        var (bits, sampleFormat, pixelType) = CogTiffGeoMetadata.ResolvePixelType(header, primary);
        var geoTransform = CogTiffGeoMetadata.ParseGeoTransform(primary);
        return new CogMetadata
        {
            Width = width,
            Height = height,
            TileWidth = tileWidth,
            TileHeight = tileHeight,
            BandCount = Math.Max(1, CogTiffGeoMetadata.FirstInt(primary, CogTiffGeoMetadata.TagSamplesPerPixel, 1)),
            BitsPerSample = bits,
            SampleFormat = sampleFormat,
            PixelType = pixelType,
            Compression = CogTiffGeoMetadata.MapCompressionName(CogTiffGeoMetadata.FirstInt(primary, CogTiffGeoMetadata.TagCompression, 1)),
            Predictor = CogTiffGeoMetadata.FirstInt(primary, CogTiffGeoMetadata.TagPredictor, 1),
            PhotometricInterpretation = CogTiffGeoMetadata.FirstInt(primary, CogTiffGeoMetadata.TagPhotometric, 1),
            PlanarConfiguration = CogTiffGeoMetadata.FirstInt(primary, CogTiffGeoMetadata.TagPlanarConfiguration, 1),
            Srid = CogTiffGeoMetadata.ParseSrid(primary),
            GeoTransform = geoTransform,
            Bounds = CogTiffGeoMetadata.ComputeBounds(geoTransform, width, height),
            NoData = primary.TryGetValue(CogTiffGeoMetadata.TagGdalNoData, out var noData) ? noData.Text : null,
            Overviews = CogTiffGeoMetadata.BuildOverviews(ifds),
            ETag = etag,
            SizeBytes = sizeBytes,
        };
    }

    private static List<Dictionary<int, TiffTagValue>> CollectIfds(ReadOnlySpan<byte> buf, TiffHeader header)
    {
        var offset = header.FirstIfdOffset;
        var seen = new HashSet<long>();
        var ifds = new List<Dictionary<int, TiffTagValue>>();
        while (offset > 0 && seen.Add(offset))
        {
            var (tags, nextIfd, needed) = ParseSingleIfd(buf, header, offset);
            if (needed is not null)
            {
                throw new HonuaCogException("invalid-metadata", "COG IFD extends beyond the fetched header buffer.");
            }

            ifds.Add(tags);
            offset = nextIfd;
        }

        if (ifds.Count == 0)
        {
            throw new HonuaCogException("invalid-metadata", "COG contains no TIFF Image File Directories.");
        }

        return ifds;
    }

    private static (Dictionary<int, TiffTagValue> Tags, long NextIfd, long? Needed) ParseSingleIfd(
        ReadOnlySpan<byte> buf,
        TiffHeader header,
        long offset)
    {
        var countSize = header.IsBigTiff ? 8 : 2;
        var entrySize = header.IsBigTiff ? 20 : 12;
        var nextSize = header.IsBigTiff ? 8 : 4;
        if (offset + countSize > buf.Length)
        {
            return ([], 0, offset + countSize + 4096);
        }

        var entryCount = header.IsBigTiff
            ? (long)CogTiffGeoMetadata.ReadUInt64(buf.Slice((int)offset, 8), header.Order)
            : CogTiffGeoMetadata.ReadUInt16(buf.Slice((int)offset, 2), header.Order);
        var ifdEnd = offset + countSize + (entryCount * entrySize) + nextSize;
        if (ifdEnd > buf.Length)
        {
            return ([], 0, ifdEnd);
        }

        var (tags, maxNeeded) = ReadIfdEntries(buf, header, new IfdSpan((int)(offset + countSize), entryCount, entrySize));
        var nextPos = (int)(offset + countSize + (entryCount * entrySize));
        var nextIfd = header.IsBigTiff
            ? (long)CogTiffGeoMetadata.ReadUInt64(buf.Slice(nextPos, 8), header.Order)
            : CogTiffGeoMetadata.ReadUInt32(buf.Slice(nextPos, 4), header.Order);
        return (tags, nextIfd, maxNeeded);
    }

    private readonly record struct IfdSpan(int StartPos, long EntryCount, int EntrySize);

    private static (Dictionary<int, TiffTagValue> Tags, long? MaxNeeded) ReadIfdEntries(
        ReadOnlySpan<byte> buf,
        TiffHeader header,
        IfdSpan span)
    {
        var tags = new Dictionary<int, TiffTagValue>();
        long? maxNeeded = null;
        var pos = span.StartPos;
        for (long i = 0; i < span.EntryCount; i++)
        {
            var entry = DecodeEntry(buf, header, pos);
            pos += span.EntrySize;
            var (value, needed) = ReadTagValue(buf, header, entry);
            if (needed is { } n)
            {
                maxNeeded = maxNeeded is { } existing ? Math.Max(existing, n) : n;
            }
            else if (value is not null)
            {
                tags[entry.Tag] = value;
            }
        }

        return (tags, maxNeeded);
    }

    private static TiffIfdEntry DecodeEntry(ReadOnlySpan<byte> buf, TiffHeader header, int pos)
    {
        var tag = CogTiffGeoMetadata.ReadUInt16(buf.Slice(pos, 2), header.Order);
        var fieldType = CogTiffGeoMetadata.ReadUInt16(buf.Slice(pos + 2, 2), header.Order);
        if (header.IsBigTiff)
        {
            return new TiffIfdEntry
            {
                Tag = tag,
                FieldType = fieldType,
                Count = (long)CogTiffGeoMetadata.ReadUInt64(buf.Slice(pos + 4, 8), header.Order),
                RawValue = buf.Slice(pos + 12, 8),
            };
        }

        return new TiffIfdEntry
        {
            Tag = tag,
            FieldType = fieldType,
            Count = CogTiffGeoMetadata.ReadUInt32(buf.Slice(pos + 4, 4), header.Order),
            RawValue = buf.Slice(pos + 8, 4),
        };
    }

    private static (TiffTagValue? Value, long? Needed) ReadTagValue(
        ReadOnlySpan<byte> buf,
        TiffHeader header,
        TiffIfdEntry entry)
    {
        var unitSize = GetTypeUnitSize(entry.FieldType);
        if (unitSize <= 0 || entry.Count <= 0)
        {
            return (null, null);
        }

        var totalBytes = unitSize * entry.Count;
        var inlineCap = header.IsBigTiff ? 8 : 4;
        ReadOnlySpan<byte> data;
        if (totalBytes <= inlineCap)
        {
            data = entry.RawValue[..(int)totalBytes];
        }
        else
        {
            var valueOffset = header.IsBigTiff
                ? (long)CogTiffGeoMetadata.ReadUInt64(entry.RawValue, header.Order)
                : CogTiffGeoMetadata.ReadUInt32(entry.RawValue, header.Order);
            if (valueOffset + totalBytes > buf.Length)
            {
                return (null, valueOffset + totalBytes);
            }

            data = buf.Slice((int)valueOffset, (int)totalBytes);
        }

        return (DecodeValues(data, entry, header.Order), null);
    }

    private static TiffTagValue DecodeValues(ReadOnlySpan<byte> data, TiffIfdEntry entry, ByteOrder order)
    {
        var count = (int)entry.Count;
        if (entry.FieldType == 2)
        {
            return new TiffTagValue(null, null, Encoding.UTF8.GetString(data).TrimEnd('\0'));
        }

        if (entry.FieldType is 11 or 12)
        {
            var doubles = new double[count];
            for (var i = 0; i < count; i++)
            {
                doubles[i] = entry.FieldType == 11
                    ? CogTiffGeoMetadata.ReadSingle(data.Slice(i * 4, 4), order)
                    : CogTiffGeoMetadata.ReadDouble(data.Slice(i * 8, 8), order);
            }

            return new TiffTagValue(null, doubles, null);
        }

        var ints = new long[count];
        for (var i = 0; i < count; i++)
        {
            ints[i] = entry.FieldType switch
            {
                1 or 7 => data[i],
                6 => (sbyte)data[i],
                3 => CogTiffGeoMetadata.ReadUInt16(data.Slice(i * 2, 2), order),
                8 => CogTiffGeoMetadata.ReadInt16(data.Slice(i * 2, 2), order),
                4 => CogTiffGeoMetadata.ReadUInt32(data.Slice(i * 4, 4), order),
                9 => CogTiffGeoMetadata.ReadInt32(data.Slice(i * 4, 4), order),
                16 or 18 => (long)CogTiffGeoMetadata.ReadUInt64(data.Slice(i * 8, 8), order),
                17 => CogTiffGeoMetadata.ReadInt64(data.Slice(i * 8, 8), order),
                _ => 0,
            };
        }

        return new TiffTagValue(ints, null, null);
    }

    private static int GetTypeUnitSize(ushort fieldType) => fieldType switch
    {
        1 or 2 or 6 or 7 => 1,
        3 or 8 => 2,
        4 or 9 or 11 => 4,
        5 or 10 or 12 or 16 or 17 or 18 => 8,
        _ => 0,
    };
}
