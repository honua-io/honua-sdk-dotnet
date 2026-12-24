// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static class ExtentCorners
{
    // An envelope sorts its corners, so an extent that crosses the antimeridian continues past the end of the world.
    // An extent whose west edge is east of its east edge has no known bounds in a CRS that does not repeat.
    public static Envelope? ToEnvelope(Coordinate southWest, Coordinate northEast, HonuaSpatialReference? crs)
    {
        if (southWest.X > northEast.X)
        {
            return ToWrappedEnvelope(southWest, northEast, crs);
        }

        return new Envelope(southWest, northEast);
    }

    private static Envelope? ToWrappedEnvelope(Coordinate southWest, Coordinate northEast, HonuaSpatialReference? crs)
    {
        return (crs is null ? WorldEdge.Degrees : WorldEdge.Of(crs)) is { } worldEdge
            && southWest.X <= worldEdge && northEast.X >= -worldEdge
            ? new Envelope(southWest.X, northEast.X + (2 * worldEdge), southWest.Y, northEast.Y)
            : null;
    }
}
