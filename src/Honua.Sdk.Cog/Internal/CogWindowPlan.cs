// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Cog.Models;

namespace Honua.Sdk.Cog.Internal;

internal sealed record CogTileSliceTarget
{
    public required int TileCol { get; init; }

    public required int TileRow { get; init; }

    public required long Offset { get; init; }

    public required long Length { get; init; }
}

// Maps the centre of an output pixel to a fractional position in the pixels of the chosen resolution level.
internal delegate (double Column, double Row) CogPixelLocator(int outputColumn, int outputRow);

internal sealed record CogWindowPlan
{
    public required CogOverviewLevel Overview { get; init; }

    public required int OutputWidth { get; init; }

    public required int OutputHeight { get; init; }

    public required CogPixelLocator Locate { get; init; }

    public required CogWindowSampling Sampling { get; init; }

    public required IReadOnlyList<CogTileSliceTarget> Tiles { get; init; }

    public required IReadOnlyList<CogTileSliceTarget> MaskTiles { get; init; }
}

internal sealed record CogDecodedTiles
{
    public required IReadOnlyDictionary<(int Column, int Row), byte[]> Samples { get; init; }

    public required IReadOnlyDictionary<(int Column, int Row), byte[]> Mask { get; init; }
}

internal sealed record CogWindowSamples(byte[] Samples, byte[] Validity);
