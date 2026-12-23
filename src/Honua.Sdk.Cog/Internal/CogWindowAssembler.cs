// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Cog.Models;

namespace Honua.Sdk.Cog.Internal;

internal sealed class CogWindowAssembler
{
    private readonly CogWindowPlan _plan;
    private readonly CogDecodedTiles _tiles;
    private readonly CogSampleType _sampleType;
    private readonly int _storedBandCount;
    private readonly double? _noData;

    internal CogWindowAssembler(CogWindowPlan plan, CogMetadata metadata, CogDecodedTiles tiles)
    {
        _plan = plan;
        _tiles = tiles;
        _sampleType = CogSampleType.For(metadata.PixelType);
        _storedBandCount = metadata.BandCount;
        _noData = _sampleType.ParseNoData(metadata.NoData);
    }

    internal CogWindowSamples Assemble()
    {
        var sampleCount = checked(_plan.OutputWidth * _plan.OutputHeight * _storedBandCount);
        var samples = new byte[checked(sampleCount * _sampleType.Size)];
        var validity = new byte[sampleCount];
        var fill = _noData ?? 0;
        for (var index = 0; index < sampleCount; index++)
        {
            var (planeIndex, x) = Math.DivRem(index, _plan.OutputWidth);
            var (band, y) = Math.DivRem(planeIndex, _plan.OutputHeight);
            var value = ReadNearest(_plan.Locate(x, y), band);
            validity[index] = value is null ? (byte)0 : (byte)1;
            _sampleType.Write(samples.AsSpan(index * _sampleType.Size, _sampleType.Size), value ?? fill);
        }

        return new CogWindowSamples(samples, validity);
    }

    private double? ReadNearest((double Column, double Row) position, int band)
        => _plan.Overview.TryGetPixel(position, out var pixel) ? ReadValidSample(pixel, band) : null;

    private double? ReadValidSample((int Column, int Row) pixel, int band)
    {
        var level = _plan.Overview;
        if (!_tiles.Samples.TryGetValue((pixel.Column / level.TileWidth, pixel.Row / level.TileHeight), out var tile) ||
            !IsUnmasked(pixel))
        {
            return null;
        }

        var pixelIndex = ((pixel.Row % level.TileHeight) * level.TileWidth) + (pixel.Column % level.TileWidth);
        var offset = ((pixelIndex * _storedBandCount) + band) * _sampleType.Size;
        var value = _sampleType.Read(tile.AsSpan(offset, _sampleType.Size));
        return level.Mask is null && _noData is { } noData && value.Equals(noData) ? null : value;
    }

    private bool IsUnmasked((int Column, int Row) pixel)
    {
        if (_plan.Overview.Mask is not { } mask)
        {
            return true;
        }

        var layout = mask.Layout;
        return _tiles.Mask.TryGetValue((pixel.Column / layout.TileWidth, pixel.Row / layout.TileHeight), out var tile)
            && mask.IsValid(tile, pixel.Column % layout.TileWidth, pixel.Row % layout.TileHeight);
    }
}
