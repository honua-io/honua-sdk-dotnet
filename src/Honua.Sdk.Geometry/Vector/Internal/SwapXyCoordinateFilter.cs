// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal sealed class SwapXyCoordinateFilter : ICoordinateSequenceFilter
{
    public static SwapXyCoordinateFilter Instance { get; } = new();

    public bool Done => false;

    public bool GeometryChanged => true;

    public void Filter(CoordinateSequence seq, int i)
    {
        var x = seq.GetX(i);
        var y = seq.GetY(i);
        seq.SetX(i, y);
        seq.SetY(i, x);
    }
}
