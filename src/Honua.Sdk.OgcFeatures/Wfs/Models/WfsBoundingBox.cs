// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions.Features;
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

    /// <summary>CRS of the box. The coordinates put longitude or easting first in every CRS, and the client sends them in the order that this CRS declares; without it, they are sent as they are, and the server reads them in the order of the layer's own CRS.</summary>
    public string? Crs { get; init; }

    /// <summary>
    /// Formats the bounding box as a WFS BBOX parameter value.
    /// </summary>
    internal string ToQueryValue()
    {
        var box = new FeatureBoundingBox { MinX = MinX, MinY = MinY, MaxX = MaxX, MaxY = MaxY, Crs = Crs }.ToOgcOrder();
        var value = string.Join(',', box.Coordinates.Select(number => number.ToString(CultureInfo.InvariantCulture)));
        return box.Crs is null ? value : $"{value},{box.Crs}";
    }
}
