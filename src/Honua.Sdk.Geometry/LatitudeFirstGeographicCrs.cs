// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry;

internal static class LatitudeFirstGeographicCrs
{
    public const string Crs84Uri = "http://www.opengis.net/def/crs/OGC/1.3/CRS84";

    private const int Wgs84 = 4326;

    // Geographic EPSG codes whose authority axis order puts latitude first; unknown codes are
    // treated as longitude-first.
    private static readonly HashSet<int> EpsgCodes =
    [
        Wgs84, 4979, 4258, 4269, 4267, 4203, 4283, 7844, 4490, 4214, 4152, 4759, 4617, 4674, 4618, 4612, 4019,
    ];

    public static bool Contains(int epsgCode) => EpsgCodes.Contains(epsgCode);

    // OGC request CRS identifiers for clients that always carry longitude-first positions:
    // WGS 84 becomes CRS84, which the server answers east-north; other latitude-first CRSs are refused.
    public static string? ToLongitudeFirstRequestCrs(string? crs)
    {
        if (!HonuaSpatialReference.TryParse(crs, out var spatialReference) ||
            spatialReference.Wkid is not { } epsgCode ||
            !Contains(epsgCode))
        {
            return crs;
        }

        return epsgCode == Wgs84
            ? Crs84Uri
            : throw new NotSupportedException(
                $"CRS '{crs}' orders latitude first, but shared feature queries return longitude-first coordinates. " +
                "Request EPSG:4326 (sent as CRS84) or a projected CRS.");
    }
}
