// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Cog.Exceptions;
using Honua.Sdk.Cog.Models;

namespace Honua.Sdk.Cog.Internal;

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

    internal static CogWindowPlan PlanWindowRead(
        CogMetadata metadata,
        CogWindowRequest request,
        CogWindowSampling sampling)
    {
        var (overview, geoTransform) = SelectOverview(metadata, MeasureOutputPixel(request, sampling.ToRasterCrs));
        overview.Mask?.RequireSupported();
        var plan = new CogWindowPlan
        {
            Overview = overview,
            OutputWidth = request.Width,
            OutputHeight = request.Height,
            Locate = CreateLocator(request, geoTransform, sampling.ToRasterCrs),
            Sampling = sampling,
            Tiles = [],
            MaskTiles = [],
        };
        return plan with
        {
            Tiles = CollectSampledTiles(overview, plan),
            MaskTiles = overview.Mask is { } mask ? CollectSampledTiles(mask.Layout, plan) : [],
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
        Int128 validityBytes = (Int128)plan.OutputWidth * plan.OutputHeight * plan.Sampling.OutputBandCount(metadata.BandCount);
        Int128 outputBytes = validityBytes * elemBytes;
        Int128 tileBytes = (Int128)plan.Overview.TileWidth * plan.Overview.TileHeight * metadata.BandCount * elemBytes;
        Int128 maskTileBytes = plan.Overview.Mask?.TileBytes ?? 0;
        Int128 totalDecoded = outputBytes + validityBytes + (plan.Tiles.Count * tileBytes) + (plan.MaskTiles.Count * maskTileBytes);
        if (outputBytes > int.MaxValue || tileBytes > int.MaxValue || maskTileBytes > int.MaxValue || totalDecoded > limits.MaxDecodedBytes)
        {
            throw new HonuaCogException(
                "byte-limit-exceeded",
                $"Decoded window and source tiles ({totalDecoded} bytes) exceed MaxDecodedBytes ({limits.MaxDecodedBytes}).");
        }
    }

    private static CogPixelLocator CreateLocator(
        CogWindowRequest request,
        CogGeoTransform geoTransform,
        Func<double, double, (double X, double Y)>? toRasterCrs)
    {
        var bounds = request.Bounds;
        var pixelWidth = (bounds.MaxX - bounds.MinX) / request.Width;
        var pixelHeight = (bounds.MaxY - bounds.MinY) / request.Height;
        return (outputColumn, outputRow) =>
        {
            var x = bounds.MinX + ((outputColumn + 0.5) * pixelWidth);
            var y = bounds.MaxY - ((outputRow + 0.5) * pixelHeight);
            var (rasterX, rasterY) = toRasterCrs is null ? (x, y) : toRasterCrs(x, y);
            return (
                (rasterX - geoTransform.OriginX) / geoTransform.PixelWidth,
                (rasterY - geoTransform.OriginY) / geoTransform.PixelHeight);
        };
    }

    private static (double Width, double Height) MeasureOutputPixel(
        CogWindowRequest request,
        Func<double, double, (double X, double Y)>? toRasterCrs)
    {
        var bounds = request.Bounds;
        var width = (bounds.MaxX - bounds.MinX) / request.Width;
        var height = (bounds.MaxY - bounds.MinY) / request.Height;
        if (toRasterCrs is null)
        {
            return (width, height);
        }

        var (x, y) = ((bounds.MinX + bounds.MaxX) / 2, (bounds.MinY + bounds.MaxY) / 2);
        return (
            DistanceBetween(toRasterCrs(x - (width / 2), y), toRasterCrs(x + (width / 2), y)),
            DistanceBetween(toRasterCrs(x, y - (height / 2)), toRasterCrs(x, y + (height / 2))));
    }

    private static double DistanceBetween((double X, double Y) first, (double X, double Y) second)
        => double.Hypot(first.X - second.X, first.Y - second.Y);

    private static CogTileSliceTarget[] CollectSampledTiles(CogOverviewLevel layout, CogWindowPlan plan)
    {
        var tiles = new SortedSet<(int Row, int Column)>();
        var previous = (Row: -1, Column: -1);
        for (var y = 0; y < plan.OutputHeight; y++)
        {
            for (var x = 0; x < plan.OutputWidth; x++)
            {
                var position = plan.Locate(x, y);
                for (var neighbour = 0; neighbour < plan.Sampling.NeighbourCount; neighbour++)
                {
                    if (!layout.TryGetPixel(plan.Sampling.NeighbourOf(position, neighbour), out var pixel))
                    {
                        continue;
                    }

                    var tile = (Row: pixel.Row / layout.TileHeight, Column: pixel.Column / layout.TileWidth);
                    if (tile != previous)
                    {
                        tiles.Add(tile);
                        previous = tile;
                    }
                }
            }
        }

        return [.. tiles.Select(tile => FindStoredTile(layout, tile)).OfType<CogTileSliceTarget>()];
    }

    private static CogTileSliceTarget? FindStoredTile(CogOverviewLevel layout, (int Row, int Column) tile)
    {
        var tilesAcross = (layout.Width + layout.TileWidth - 1L) / layout.TileWidth;
        var index = (tile.Row * tilesAcross) + tile.Column;
        if (index >= layout.TileOffsets.Count || index >= layout.TileByteCounts.Count || layout.TileByteCounts[(int)index] <= 0)
        {
            return null;
        }

        return new CogTileSliceTarget
        {
            TileCol = tile.Column,
            TileRow = tile.Row,
            Offset = layout.TileOffsets[(int)index],
            Length = layout.TileByteCounts[(int)index],
        };
    }

    private static (CogOverviewLevel Overview, CogGeoTransform GeoTransform) SelectOverview(
        CogMetadata metadata,
        (double Width, double Height) outputPixel)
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

        var chosen = metadata.Overviews[0];
        var chosenGt = gt;

        for (var i = 1; i < metadata.Overviews.Count; i++)
        {
            var level = metadata.Overviews[i];
            if (level.Width <= 0 || level.Height <= 0 || (level.Mask is null && chosen.Mask is not null))
            {
                continue;
            }

            var scaleX = (double)metadata.Width / level.Width;
            var scaleY = (double)metadata.Height / level.Height;
            if (Math.Abs(gt.PixelWidth * scaleX) <= outputPixel.Width && Math.Abs(gt.PixelHeight * scaleY) <= outputPixel.Height)
            {
                chosen = level;
                chosenGt = gt with { PixelWidth = gt.PixelWidth * scaleX, PixelHeight = gt.PixelHeight * scaleY };
            }
        }

        return (chosen, chosenGt);
    }
}
