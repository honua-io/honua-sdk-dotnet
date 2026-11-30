// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Models;

namespace Honua.Sdk.Cog.Internal;

internal sealed record CogTileSliceTarget
{
    public required int TileCol { get; init; }

    public required int TileRow { get; init; }

    public required long Offset { get; init; }

    public required long Length { get; init; }
}

internal sealed record CogWindowPlan
{
    public required CogOverviewLevel Overview { get; init; }

    public required CogBounds Bounds { get; init; }

    public required int OutputWidth { get; init; }

    public required int OutputHeight { get; init; }

    public required double ColMin { get; init; }

    public required double ColMax { get; init; }

    public required double RowMin { get; init; }

    public required double RowMax { get; init; }

    public required IReadOnlyList<CogTileSliceTarget> Tiles { get; init; }
}

internal static class CogWindowReader
{
    internal static void ValidateWindowRequest(CogWindowRequest request, HonuaCogTransferLimits limits)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Bounds);
        if (!double.IsFinite(request.Bounds.MinX) || !double.IsFinite(request.Bounds.MinY) ||
            !double.IsFinite(request.Bounds.MaxX) || !double.IsFinite(request.Bounds.MaxY) ||
            request.Bounds.MinX >= request.Bounds.MaxX || request.Bounds.MinY >= request.Bounds.MaxY)
        {
            throw new HonuaCogException("invalid-window", "Window bounds must be finite with MinX < MaxX and MinY < MaxY.");
        }

        if (request.Width <= 0 || request.Height <= 0)
        {
            throw new HonuaCogException("invalid-window", "Window width and height must be positive integers.");
        }

        var pixels = (long)request.Width * request.Height;
        if (pixels > limits.MaxWindowPixels)
        {
            throw new HonuaCogException(
                "invalid-window",
                $"Requested window ({request.Width}x{request.Height}) exceeds MaxWindowPixels ({limits.MaxWindowPixels}).");
        }
    }

    internal static CogWindowPlan PlanWindowRead(CogMetadata metadata, CogWindowRequest request)
    {
        var (overview, gt) = SelectOverview(metadata, request);
        var colA = (request.Bounds.MinX - gt.OriginX) / gt.PixelWidth;
        var colB = (request.Bounds.MaxX - gt.OriginX) / gt.PixelWidth;
        var rowA = (request.Bounds.MaxY - gt.OriginY) / gt.PixelHeight;
        var rowB = (request.Bounds.MinY - gt.OriginY) / gt.PixelHeight;
        var colMin = Math.Min(colA, colB);
        var colMax = Math.Max(colA, colB);
        var rowMin = Math.Min(rowA, rowB);
        var rowMax = Math.Max(rowA, rowB);

        var targets = CollectIntersectingTiles(
            overview,
            new PixelWindowBounds { ColMin = colMin, ColMax = colMax, RowMin = rowMin, RowMax = rowMax });
        return new CogWindowPlan
        {
            Overview = overview,
            Bounds = request.Bounds,
            OutputWidth = request.Width,
            OutputHeight = request.Height,
            ColMin = colMin,
            ColMax = colMax,
            RowMin = rowMin,
            RowMax = rowMax,
            Tiles = targets,
        };
    }

    internal static void ValidateDecodedBudget(CogWindowPlan plan, CogMetadata metadata, HonuaCogTransferLimits limits)
    {
        if (plan.OutputWidth <= 0 || plan.OutputHeight <= 0 ||
            plan.Overview.TileWidth <= 0 || plan.Overview.TileHeight <= 0 ||
            metadata.BandCount <= 0)
        {
            throw new HonuaCogException("invalid-metadata", "COG window and tile dimensions must be positive.");
        }

        Int128 elemBytes = CogTileCodec.PixelByteWidth(metadata.PixelType);
        Int128 outputBytes = (Int128)plan.OutputWidth * plan.OutputHeight * metadata.BandCount * elemBytes;
        Int128 tileBytes = (Int128)plan.Overview.TileWidth * plan.Overview.TileHeight * metadata.BandCount * elemBytes;
        Int128 totalDecoded = outputBytes + ((Int128)plan.Tiles.Count * tileBytes);
        if (outputBytes > int.MaxValue || tileBytes > int.MaxValue || totalDecoded > limits.MaxDecodedBytes)
        {
            throw new HonuaCogException(
                "byte-limit-exceeded",
                $"Decoded window and source tiles ({totalDecoded} bytes) exceed MaxDecodedBytes ({limits.MaxDecodedBytes}).");
        }
    }

    internal static byte[] DecodeTileBytes(
        byte[] compressed,
        CogMetadata metadata,
        CogOverviewLevel level,
        long maxDecodedBytes = int.MaxValue)
        => CogTileCodec.DecodeTileBytes(compressed, metadata, level, maxDecodedBytes);

    internal static byte[] AssembleWindow(
        CogWindowPlan plan,
        IReadOnlyDictionary<(int Col, int Row), byte[]> tiles,
        CogMetadata metadata)
    {
        var outW = plan.OutputWidth;
        var outH = plan.OutputHeight;
        var bands = metadata.BandCount;
        var elemBytes = CogTileCodec.PixelByteWidth(metadata.PixelType);
        var pixelStride = checked(bands * elemBytes);
        var planeSize = checked(outW * outH * elemBytes);
        var output = new byte[checked(bands * planeSize)];
        var colStep = (plan.ColMax - plan.ColMin) / outW;
        var rowStep = (plan.RowMax - plan.RowMin) / outH;

        for (var outY = 0; outY < outH; outY++)
        {
            var srcY = (int)Math.Floor(plan.RowMin + ((outY + 0.5) * rowStep));
            if (srcY < 0 || srcY >= plan.Overview.Height)
            {
                continue;
            }

            var ty = srcY / plan.Overview.TileHeight;
            var localY = srcY % plan.Overview.TileHeight;
            CopyScanline(
                tiles,
                output,
                new ScanlineContext
                {
                    Plan = plan,
                    OutY = outY,
                    TileRow = ty,
                    LocalY = localY,
                    ColStep = colStep,
                    Bands = bands,
                    ElemBytes = elemBytes,
                    PixelStride = pixelStride,
                    PlaneSize = planeSize,
                });
        }

        return output;
    }

    private readonly record struct PixelWindowBounds
    {
        public required double ColMin { get; init; }

        public required double ColMax { get; init; }

        public required double RowMin { get; init; }

        public required double RowMax { get; init; }
    }

    private readonly record struct ScanlineContext
    {
        public required CogWindowPlan Plan { get; init; }

        public required int OutY { get; init; }

        public required int TileRow { get; init; }

        public required int LocalY { get; init; }

        public required double ColStep { get; init; }

        public required int Bands { get; init; }

        public required int ElemBytes { get; init; }

        public required int PixelStride { get; init; }

        public required int PlaneSize { get; init; }
    }

    private static List<CogTileSliceTarget> CollectIntersectingTiles(CogOverviewLevel overview, PixelWindowBounds bounds)
    {
        var tilesAcross = (int)Math.Ceiling((double)overview.Width / overview.TileWidth);
        var tilesDown = (int)Math.Ceiling((double)overview.Height / overview.TileHeight);
        var txStart = Math.Max(0, (int)Math.Floor(bounds.ColMin / overview.TileWidth));
        var txEnd = Math.Min(tilesAcross - 1, (int)Math.Floor(Math.Max(bounds.ColMax - 1e-9, bounds.ColMin) / overview.TileWidth));
        var tyStart = Math.Max(0, (int)Math.Floor(bounds.RowMin / overview.TileHeight));
        var tyEnd = Math.Min(tilesDown - 1, (int)Math.Floor(Math.Max(bounds.RowMax - 1e-9, bounds.RowMin) / overview.TileHeight));

        var targets = new List<CogTileSliceTarget>();
        for (var ty = tyStart; ty <= tyEnd; ty++)
        {
            for (var tx = txStart; tx <= txEnd; tx++)
            {
                var idx = ((long)ty * tilesAcross) + tx;
                if (idx < 0 || idx >= overview.TileOffsets.Count || idx >= overview.TileByteCounts.Count)
                {
                    continue;
                }

                var tileIndex = (int)idx;
                var byteLen = overview.TileByteCounts[tileIndex];
                if (byteLen > 0)
                {
                    targets.Add(new CogTileSliceTarget
                    {
                        TileCol = tx,
                        TileRow = ty,
                        Offset = overview.TileOffsets[tileIndex],
                        Length = byteLen,
                    });
                }
            }
        }

        return targets;
    }

    private static void CopyScanline(
        IReadOnlyDictionary<(int Col, int Row), byte[]> tiles,
        byte[] output,
        ScanlineContext ctx)
    {
        var plan = ctx.Plan;
        for (var outX = 0; outX < plan.OutputWidth; outX++)
        {
            var srcX = (int)Math.Floor(plan.ColMin + ((outX + 0.5) * ctx.ColStep));
            if (srcX < 0 || srcX >= plan.Overview.Width)
            {
                continue;
            }

            var tx = srcX / plan.Overview.TileWidth;
            var localX = srcX % plan.Overview.TileWidth;
            if (!tiles.TryGetValue((tx, ctx.TileRow), out var tileBuf))
            {
                continue;
            }

            var srcOffset = ((ctx.LocalY * plan.Overview.TileWidth) + localX) * ctx.PixelStride;
            var dstPixelOffset = ((ctx.OutY * plan.OutputWidth) + outX) * ctx.ElemBytes;
            for (var band = 0; band < ctx.Bands; band++)
            {
                Buffer.BlockCopy(
                    tileBuf,
                    srcOffset + (band * ctx.ElemBytes),
                    output,
                    (band * ctx.PlaneSize) + dstPixelOffset,
                    ctx.ElemBytes);
            }
        }
    }

    private static (CogOverviewLevel Overview, CogGeoTransform GeoTransform) SelectOverview(
        CogMetadata metadata,
        CogWindowRequest request)
    {
        if (metadata.GeoTransform is not { } gt || metadata.Overviews.Count == 0)
        {
            throw new HonuaCogException("unsupported-extent", "COG lacks georeferencing or tiled overviews.");
        }

        const double epsilon = 1e-12;
        if (Math.Abs(gt.RotationX) > epsilon
            || Math.Abs(gt.RotationY) > epsilon
            || Math.Abs(gt.PixelWidth) <= epsilon
            || Math.Abs(gt.PixelHeight) <= epsilon)
        {
            throw new HonuaCogException("unsupported-extent", "Rotated or degenerate COG geotransforms are not supported.");
        }

        var targetPxX = (request.Bounds.MaxX - request.Bounds.MinX) / request.Width;
        var targetPxY = (request.Bounds.MaxY - request.Bounds.MinY) / request.Height;
        var chosen = metadata.Overviews[0];
        var chosenGt = gt;

        for (var i = 1; i < metadata.Overviews.Count; i++)
        {
            var level = metadata.Overviews[i];
            if (level.Width <= 0 || level.Height <= 0)
            {
                continue;
            }

            var scaleX = (double)metadata.Width / level.Width;
            var scaleY = (double)metadata.Height / level.Height;
            if (Math.Abs(gt.PixelWidth * scaleX) <= targetPxX && Math.Abs(gt.PixelHeight * scaleY) <= targetPxY)
            {
                chosen = level;
                chosenGt = gt with { PixelWidth = gt.PixelWidth * scaleX, PixelHeight = gt.PixelHeight * scaleY };
            }
        }

        return (chosen, chosenGt);
    }
}
