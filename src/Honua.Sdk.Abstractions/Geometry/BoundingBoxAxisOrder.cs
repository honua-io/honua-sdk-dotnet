// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Geometry;

// FeatureBoundingBox always holds longitude or easting in X. OGC services write and read boxes in the order of the CRS name.
internal static class BoundingBoxAxisOrder
{
    public static FeatureBoundingBox FromOgcOrder(this FeatureBoundingBox box)
        => CrsName.TryParse(box.Crs, out var name) && name.IsNorthFirst ? box.WithSwappedAxes() : box;

    public static OgcBoundingBox ToOgcOrder(this FeatureBoundingBox box)
    {
        var crs = CrsRequestText.ToOgcUriOfEitherOrder(box.Crs);
        var ordered = CrsName.TryParse(crs, out var name) && name.IsNorthFirst ? box.WithSwappedAxes() : box;
        return new OgcBoundingBox([ordered.MinX, ordered.MinY, ordered.MaxX, ordered.MaxY], crs);
    }

    private static FeatureBoundingBox WithSwappedAxes(this FeatureBoundingBox box)
        => box with { MinX = box.MinY, MinY = box.MinX, MaxX = box.MaxY, MaxY = box.MaxX };
}

internal sealed record OgcBoundingBox(IReadOnlyList<double> Coordinates, string? Crs);
