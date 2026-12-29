// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry;

// The easting of the antimeridian in a CRS whose eastings cover the whole world from -edge to +edge.
internal static class WorldEdge
{
    public const double Degrees = 180;

    private const double HalfEquatorInMeters = 20037508.342789244;

    public static double? Of(HonuaSpatialReference? crs) => crs switch
    {
        { IsGeographic: true } => Degrees,
        { EpsgOrEsriCode: 3857 or 3395 or 4087 or 32662 or 54004 } => HalfEquatorInMeters,
        _ => null,
    };
}
