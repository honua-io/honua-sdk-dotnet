// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Geometry;

namespace Honua.Sdk.OgcFeatures.Wfs.Models;

/// <summary>
/// A bounding box for spatial queries.
/// </summary>
public sealed class WfsBoundingBox
{
    /// <summary>Minimum X (longitude) coordinate.</summary>
    public required double MinX { get; init; }

    /// <summary>Minimum Y (latitude) coordinate.</summary>
    public required double MinY { get; init; }

    /// <summary>Maximum X (longitude) coordinate.</summary>
    public required double MaxX { get; init; }

    /// <summary>Maximum Y (latitude) coordinate.</summary>
    public required double MaxY { get; init; }

    /// <summary>Optional CRS of the box; coordinates put longitude or easting first, so EPSG:4326 is sent as CRS84 and other CRSs that put latitude or northing first are refused.</summary>
    public string? Crs { get; init; }

    /// <summary>
    /// Formats the bounding box as a WFS BBOX parameter value.
    /// </summary>
    internal string ToQueryValue()
    {
        var value = FormattableString.Invariant($"{MinX},{MinY},{MaxX},{MaxY}");
        return CrsRequestText.ToLongitudeFirstOgcUri(Crs) is { } crs ? $"{value},{crs}" : value;
    }
}
