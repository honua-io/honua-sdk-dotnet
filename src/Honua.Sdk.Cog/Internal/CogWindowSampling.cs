// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Cog.Internal;

internal sealed record CogWindowSampling
{
    internal static CogWindowSampling Default { get; } = new();

    public IReadOnlyList<int>? OneBasedBands { get; init; }

    public double? NoData { get; init; }

    public bool Interpolate { get; init; }

    public Func<double, double, (double X, double Y)>? ToRasterCrs { get; init; }

    internal int NeighbourCount => Interpolate ? 4 : 1;

    internal (double Column, double Row) NeighbourOf((double Column, double Row) position, int neighbour)
        => Interpolate
            ? (position.Column - 0.5 + (neighbour & 1), position.Row - 0.5 + (neighbour >> 1))
            : position;

    internal int OutputBandCount(int storedBandCount) => OneBasedBands?.Count ?? storedBandCount;
}
