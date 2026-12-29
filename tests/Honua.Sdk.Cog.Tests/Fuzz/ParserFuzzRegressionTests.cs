// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Internal;
using Honua.Sdk.Cog.Models;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.Cog.Zarr.Internal;
using Xunit;

namespace Honua.Sdk.Cog.Tests.Fuzz;

#pragma warning disable CA5394 // Deterministic seeded regression tests.
public sealed class ParserFuzzRegressionTests
{
    private const int Seed = 20261226;

    [Fact]
    public void NegativeLimitsAndOverflowDimensions_ThrowDomainExceptions()
    {
        Assert.Throws<HonuaCogException>(() => TiffLzwDecoder.Decompress([0x80, 0x00], -1));

        var mask = new CogMaskLevel
        {
            Layout = new CogOverviewLevel
            {
                Index = 0,
                Width = 8,
                Height = 8,
                TileWidth = 8,
                TileHeight = int.MaxValue,
                TileOffsets = [0],
                TileByteCounts = [0],
            },
            Compression = "NONE",
            BitsPerSample = 8,
            FillOrder = 1,
            Predictor = 1,
        };
        Assert.Throws<HonuaCogException>(() => CogTileCodec.DecodeMaskTileBytes([1, 2, 3], mask));
    }

    [Fact]
    public void ZarrDataType_OverflowingSizes_ReturnNull()
    {
        var unicodeMeta = new ZarrArrayMetadata
        {
            Format = ZarrFormatVersion.V2,
            NodeType = ZarrNodeType.Array,
            DataType = "<U1000000000",
        };
        Assert.Null(ZarrDataType.ElementSize(unicodeMeta));

        var structMeta = new ZarrArrayMetadata
        {
            Format = ZarrFormatVersion.V2,
            NodeType = ZarrNodeType.Array,
            RawMetadata = JsonElement.Parse("""{"dtype":[["a","<i4",[100000,100000]]]}"""),
        };
        Assert.Null(ZarrDataType.ElementSize(structMeta));
    }

    [Fact]
    public void CorruptedZlibStreams_WrapIntoDomainExceptions()
    {
        var meta = new CogMetadata
        {
            Width = 4,
            Height = 4,
            TileWidth = 2,
            TileHeight = 2,
            BandCount = 1,
            BitsPerSample = 8,
            SampleFormat = 1,
            PixelType = "uint8",
            Compression = "DEFLATE",
            Predictor = 1,
            PhotometricInterpretation = 1,
            PlanarConfiguration = 1,
            GeoTransform = new CogGeoTransform { OriginX = 0, PixelWidth = 1, RotationX = 0, OriginY = 0, RotationY = 0, PixelHeight = -1 },
            Bounds = new CogBounds { MinX = 0, MinY = -4, MaxX = 4, MaxY = 0 },
            Overviews = [],
        };
        var level = new CogOverviewLevel
        {
            Index = 0,
            Width = 4,
            Height = 4,
            TileWidth = 2,
            TileHeight = 2,
            TileOffsets = [0],
            TileByteCounts = [8],
        };
        var zarrMeta = new ZarrArrayMetadata
        {
            Format = ZarrFormatVersion.V3,
            NodeType = ZarrNodeType.Array,
            Codecs = ["zlib"],
            Chunks = [4],
            DataType = "uint8",
        };

        var rng = new Random(Seed);
        for (var i = 0; i < 1_500; i++)
        {
            var buf = new byte[rng.Next(1, 48)];
            rng.NextBytes(buf);
            Assert.Throws<HonuaCogException>(() => CogTileCodec.DecodeTileBytes(buf, new CogTileDecodeSpec(meta, level, 64)));
            Assert.Throws<InvalidDataException>(() => ZarrChunkDecoder.Decode(buf, zarrMeta, 64));
        }
    }
}
