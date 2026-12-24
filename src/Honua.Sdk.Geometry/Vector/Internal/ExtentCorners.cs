// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Vector.Internal;

internal static class ExtentCorners
{
    // An envelope sorts its corners, so an extent that crosses the antimeridian continues past 180 degrees.
    public static Envelope ToEnvelope(Coordinate southWest, Coordinate northEast)
    {
        var crossesAntimeridian = southWest.X > northEast.X && southWest.X <= 180 && northEast.X >= -180;
        return new Envelope(southWest.X, crossesAntimeridian ? northEast.X + 360 : northEast.X, southWest.Y, northEast.Y);
    }
}
