// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;

namespace Honua.Sdk.Abstractions.Http;

internal static class OgcBbox
{
    public static string Format(IReadOnlyList<double> bbox)
    {
        ArgumentNullException.ThrowIfNull(bbox);
        EnsureValid(bbox);
        return string.Join(",", bbox.Select(static d => d.ToString(CultureInfo.InvariantCulture)));
    }

    public static void EnsureValid(IReadOnlyList<double> bbox)
    {
        EnsureFinite(bbox);
        EnsureOrdered(bbox);
    }

    private static void EnsureFinite(IReadOnlyList<double> bbox)
    {
        if (bbox.Count is not (4 or 6))
        {
            throw new ArgumentException("Bounding box must contain 4 (2D) or 6 (3D) finite coordinates.", nameof(bbox));
        }

        for (var i = 0; i < bbox.Count; i++)
        {
            if (!double.IsFinite(bbox[i]))
            {
                throw new ArgumentException("Bounding box coordinates must be finite numbers.", nameof(bbox));
            }
        }
    }

    private static void EnsureOrdered(IReadOnlyList<double> bbox)
    {
        var is3D = bbox.Count == 6;
        var minX = bbox[0];
        var minY = bbox[1];
        var maxX = is3D ? bbox[3] : bbox[2];
        var maxY = is3D ? bbox[4] : bbox[3];

        if (minY > maxY)
        {
            throw new ArgumentException("Bounding box minY must be less than or equal to maxY.", nameof(bbox));
        }

        if (is3D && bbox[2] > bbox[5])
        {
            throw new ArgumentException("Bounding box minZ must be less than or equal to maxZ.", nameof(bbox));
        }

        // OGC API Features allows antimeridian-crossing geographic bounding boxes where
        // west > east within [-180, 180]. Reject inverted X bounds outside geographic longitude range.
        if (minX > maxX && (minX is < -180.0 or > 180.0 || maxX is < -180.0 or > 180.0))
        {
            throw new ArgumentException(
                "Bounding box minX must be less than or equal to maxX unless crossing the antimeridian within [-180, 180].",
                nameof(bbox));
        }
    }
}
