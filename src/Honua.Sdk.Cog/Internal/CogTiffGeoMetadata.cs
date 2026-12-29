// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Buffers.Binary;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Models;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.Cog.Internal;

internal static class CogTiffGeoMetadata
{
    internal const int TagNewSubfileType = 254;
    internal const int TagImageWidth = 256;
    internal const int TagImageLength = 257;
    internal const int TagBitsPerSample = 258;
    internal const int TagCompression = 259;
    internal const int TagPhotometric = 262;
    internal const int TagFillOrder = 266;
    internal const int TagSamplesPerPixel = 277;
    internal const int TagPlanarConfiguration = 284;
    internal const int TagPredictor = 317;
    internal const int TagTileWidth = 322;
    internal const int TagTileLength = 323;
    internal const int TagTileOffsets = 324;
    internal const int TagTileByteCounts = 325;
    internal const int TagSampleFormat = 339;
    internal const int TagModelPixelScale = 33550;
    internal const int TagModelTiepoint = 33922;
    internal const int TagModelTransformation = 34264;
    internal const int TagGeoKeyDirectory = 34735;
    internal const int TagGdalNoData = 42113;

    internal const int MaxImageDimension = 1 << 29;
    internal const int MaxTileDimension = 65_536;
    internal const int MaxBandCount = 4_096;

    private const int KeyModelType = 1024;
    private const int KeyRasterType = 1025;
    private const int KeyGeographicCrs = 2048;
    private const int KeyProjectedCrs = 3072;
    private const int ProjectedModel = 1;
    private const int GeocentricModel = 3;
    private const int PixelIsPoint = 2;
    private const int UserDefined = 32767;
    private const int ReducedImageFlag = 1;
    private const int TransparencyMaskFlag = 4;

    internal static (int Bits, int SampleFormat, string PixelType) ResolvePixelType(
        TiffHeader header,
        Dictionary<int, TiffTagValue> primary)
    {
        EnsureUniformTagValues(primary, TagBitsPerSample, "bitsPerSample");
        EnsureUniformTagValues(primary, TagSampleFormat, "sampleFormat");
        var bits = FirstInt(primary, TagBitsPerSample, 8);
        var sampleFormat = FirstInt(primary, TagSampleFormat, 1);
        var pixelType = (sampleFormat, bits) switch
        {
            (1, 8) => "uint8",
            (2, 8) => "int8",
            (1, 16) => "uint16",
            (2, 16) => "int16",
            (1, 32) => "uint32",
            (2, 32) => "int32",
            (3, 32) => "float32",
            (3, 64) => "float64",
            _ => throw new HonuaCogException(
                "unsupported-sample-type",
                $"Unsupported TIFF sample layout (sampleFormat={sampleFormat}, bitsPerSample={bits})."),
        };

        if (header.Order == ByteOrder.BigEndian && bits > 8)
        {
            throw new HonuaCogException(
                "unsupported-sample-type",
                "Big-endian multi-byte COG samples are not supported for direct client-side decoding.");
        }

        return (bits, sampleFormat, pixelType);
    }

    private static void EnsureUniformTagValues(Dictionary<int, TiffTagValue> tags, int tag, string label)
    {
        if (!tags.TryGetValue(tag, out var value) || value.Integers is not { Length: > 1 } ints)
        {
            return;
        }

        var first = ints[0];
        for (var i = 1; i < ints.Length; i++)
        {
            if (ints[i] != first)
            {
                throw new HonuaCogException(
                    "unsupported-sample-type",
                    $"Heterogeneous TIFF {label} values across bands are not supported.");
            }
        }
    }

    internal static (int? Srid, bool IsCustom) ParseCrs(Dictionary<int, TiffTagValue> tags)
    {
        var keys = ReadShortGeoKeys(tags);
        var isProjected = keys.ContainsKey(KeyProjectedCrs) || keys.GetValueOrDefault(KeyModelType) == ProjectedModel;
        var isGeocentric = !isProjected && keys.GetValueOrDefault(KeyModelType) == GeocentricModel;
        if (!keys.TryGetValue(isProjected ? KeyProjectedCrs : KeyGeographicCrs, out var code))
        {
            return (null, isProjected || isGeocentric);
        }

        var srid = code is 0 or UserDefined ? null : isGeocentric ? ToGeocentricCode(code) : code;
        return (srid, srid is null);
    }

    // A geocentric file names its CRS either directly or by the geographic CRS on the same datum.
    private static int? ToGeocentricCode(int code) => code switch
    {
        4326 or 4979 => 4978,
        4258 or 4937 => 4936,
        _ => HonuaSpatialReference.FromWkid(code).IsGeographic ? null : code,
    };

    internal static CogGeoTransform? ParseGeoTransform(Dictionary<int, TiffTagValue> tags)
    {
        var transform = ReadGeoTransform(tags);
        return transform is not null && ReadShortGeoKeys(tags).GetValueOrDefault(KeyRasterType) == PixelIsPoint
            ? MoveOriginFromPixelCentreToCorner(transform)
            : transform;
    }

    private static Dictionary<int, int> ReadShortGeoKeys(Dictionary<int, TiffTagValue> tags)
    {
        const int headerLength = 4;
        const int entryLength = 4;
        var keys = new Dictionary<int, int>();
        if (!tags.TryGetValue(TagGeoKeyDirectory, out var value) || value.Integers is not { Length: >= headerLength } directory)
        {
            return keys;
        }

        foreach (var entry in directory.Skip(headerLength).Chunk(entryLength).Take((int)Math.Clamp(directory[3], 0, int.MaxValue)))
        {
            if (entry is [var key, 0, _, var keyValue])
            {
                keys[(int)key] = (int)keyValue;
            }
        }

        return keys;
    }

    private static CogGeoTransform MoveOriginFromPixelCentreToCorner(CogGeoTransform transform) => transform with
    {
        OriginX = transform.OriginX - (0.5 * (transform.PixelWidth + transform.RotationX)),
        OriginY = transform.OriginY - (0.5 * (transform.RotationY + transform.PixelHeight)),
    };

    private static CogGeoTransform? ReadGeoTransform(Dictionary<int, TiffTagValue> tags)
    {
        if (tags.TryGetValue(TagModelTransformation, out var matrixVal) && matrixVal.Doubles is { Length: >= 16 } m)
        {
            return new CogGeoTransform
            {
                OriginX = m[3],
                PixelWidth = m[0],
                RotationX = m[1],
                OriginY = m[7],
                RotationY = m[4],
                PixelHeight = m[5],
            };
        }

        if (tags.TryGetValue(TagModelPixelScale, out var scaleVal) && scaleVal.Doubles is { Length: >= 2 } s &&
            tags.TryGetValue(TagModelTiepoint, out var tieVal) && tieVal.Doubles is { Length: >= 6 } t &&
            s[0] > 0 && s[1] > 0)
        {
            return new CogGeoTransform
            {
                OriginX = t[3] - (t[0] * s[0]),
                PixelWidth = s[0],
                RotationX = 0.0,
                OriginY = t[4] + (t[1] * s[1]),
                RotationY = 0.0,
                PixelHeight = -s[1],
            };
        }

        return null;
    }

    internal static CogBounds? ComputeBounds(CogGeoTransform? gt, int width, int height)
    {
        if (gt is null || width <= 0 || height <= 0)
        {
            return null;
        }

        var x2 = gt.OriginX + (gt.PixelWidth * width);
        var y2 = gt.OriginY + (gt.PixelHeight * height);
        return new CogBounds
        {
            MinX = Math.Min(gt.OriginX, x2),
            MinY = Math.Min(gt.OriginY, y2),
            MaxX = Math.Max(gt.OriginX, x2),
            MaxY = Math.Max(gt.OriginY, y2),
        };
    }

    internal static CogOverviewLevel[] BuildOverviews(List<Dictionary<int, TiffTagValue>> ifds)
    {
        var levels = new List<CogOverviewLevel>(ifds.Count);
        var masks = new List<CogMaskLevel>();
        for (var i = 0; i < ifds.Count; i++)
        {
            var tags = ifds[i];
            var layout = ReadTileLayout(i, tags);
            var subfileType = FirstInt(tags, TagNewSubfileType, 0);
            if ((subfileType & TransparencyMaskFlag) != 0)
            {
                masks.Add(ReadMask(layout, tags));
            }
            else if ((i == 0 || (subfileType & ReducedImageFlag) != 0) && layout is { TileWidth: > 0, TileHeight: > 0 })
            {
                levels.Add(layout);
            }
        }

        return [.. levels.Select(level => level with { Mask = masks.Find(mask => HaveSameSize(mask.Layout, level)) })];
    }

    private static bool HaveSameSize(CogOverviewLevel first, CogOverviewLevel second)
        => first.Width == second.Width && first.Height == second.Height;

    private static CogOverviewLevel ReadTileLayout(int index, Dictionary<int, TiffTagValue> tags) => new()
    {
        Index = index,
        Width = ReadBoundedDimension(tags, TagImageWidth, MaxImageDimension),
        Height = ReadBoundedDimension(tags, TagImageLength, MaxImageDimension),
        TileWidth = ReadBoundedDimension(tags, TagTileWidth, MaxTileDimension),
        TileHeight = ReadBoundedDimension(tags, TagTileLength, MaxTileDimension),
        TileOffsets = tags.TryGetValue(TagTileOffsets, out var offsets) && offsets.Integers is not null ? offsets.Integers : [],
        TileByteCounts = tags.TryGetValue(TagTileByteCounts, out var counts) && counts.Integers is not null ? counts.Integers : [],
    };

    private static CogMaskLevel ReadMask(CogOverviewLevel layout, Dictionary<int, TiffTagValue> tags) => new()
    {
        Layout = layout,
        Compression = MapCompressionName(FirstInt(tags, TagCompression, 1)),
        BitsPerSample = FirstInt(tags, TagBitsPerSample, 1),
        FillOrder = FirstInt(tags, TagFillOrder, 1),
        Predictor = FirstInt(tags, TagPredictor, 1),
    };

    internal static int ReadBoundedDimension(Dictionary<int, TiffTagValue> tags, int tag, int maxValue)
    {
        if (!tags.TryGetValue(tag, out var value) || value.Integers is not { Length: > 0 } ints)
        {
            return 0;
        }

        var raw = ints[0];
        if (raw < 0 || raw > maxValue)
        {
            throw new HonuaCogException(
                "invalid-metadata",
                $"COG {DimensionLabel(tag)} ({raw}) exceeds the supported dimension ceiling ({maxValue}).");
        }

        return (int)raw;
    }

    private static string DimensionLabel(int tag) => tag switch
    {
        TagImageWidth => "image width",
        TagImageLength => "image height",
        TagTileWidth => "tile width",
        TagTileLength => "tile height",
        TagSamplesPerPixel => "band count",
        _ => $"tag {tag}",
    };

    internal static int FirstInt(Dictionary<int, TiffTagValue> tags, int tag, int fallback)
    {
        if (!tags.TryGetValue(tag, out var value) || value.Integers is not { Length: > 0 } ints)
        {
            return fallback;
        }

        var raw = ints[0];
        if (raw is < int.MinValue or > int.MaxValue)
        {
            throw new HonuaCogException("invalid-metadata", $"COG tag {tag} value ({raw}) is out of Int32 range.");
        }

        return (int)raw;
    }

    internal static string MapCompressionName(int code) => code switch
    {
        1 => "NONE",
        5 => "LZW",
        6 or 7 => "JPEG",
        8 or 32946 => "DEFLATE",
        50000 => "ZSTD",
        50001 => "WEBP",
        _ => $"UNKNOWN({code})",
    };

    internal static ushort ReadUInt16(ReadOnlySpan<byte> s, ByteOrder order)
        => order == ByteOrder.LittleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16BigEndian(s);

    internal static short ReadInt16(ReadOnlySpan<byte> s, ByteOrder order)
        => order == ByteOrder.LittleEndian ? BinaryPrimitives.ReadInt16LittleEndian(s) : BinaryPrimitives.ReadInt16BigEndian(s);

    internal static uint ReadUInt32(ReadOnlySpan<byte> s, ByteOrder order)
        => order == ByteOrder.LittleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(s) : BinaryPrimitives.ReadUInt32BigEndian(s);

    internal static int ReadInt32(ReadOnlySpan<byte> s, ByteOrder order)
        => order == ByteOrder.LittleEndian ? BinaryPrimitives.ReadInt32LittleEndian(s) : BinaryPrimitives.ReadInt32BigEndian(s);

    internal static ulong ReadUInt64(ReadOnlySpan<byte> s, ByteOrder order)
        => order == ByteOrder.LittleEndian ? BinaryPrimitives.ReadUInt64LittleEndian(s) : BinaryPrimitives.ReadUInt64BigEndian(s);

    internal static long ReadInt64(ReadOnlySpan<byte> s, ByteOrder order)
        => order == ByteOrder.LittleEndian ? BinaryPrimitives.ReadInt64LittleEndian(s) : BinaryPrimitives.ReadInt64BigEndian(s);

    internal static float ReadSingle(ReadOnlySpan<byte> s, ByteOrder order)
        => order == ByteOrder.LittleEndian ? BinaryPrimitives.ReadSingleLittleEndian(s) : BinaryPrimitives.ReadSingleBigEndian(s);

    internal static double ReadDouble(ReadOnlySpan<byte> s, ByteOrder order)
        => order == ByteOrder.LittleEndian ? BinaryPrimitives.ReadDoubleLittleEndian(s) : BinaryPrimitives.ReadDoubleBigEndian(s);
}
