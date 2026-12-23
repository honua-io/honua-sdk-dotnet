// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry;

// Names the CRS that a reply states for its coordinates, in the spelling that keeps their axis order.
internal static class StatedCrs
{
    public static string? FromCodes(int? wkid, int? latestWkid, string? wkt)
        => HonuaSpatialReference.LabelFor(wkid, latestWkid) ?? (string.IsNullOrWhiteSpace(wkt) ? null : wkt);

    public static string? FromName(string? name)
        => CrsName.TryParse(name, out var crs) && !crs.IsLatitudeFirst && crs.Reference.CrsText is { } label
            ? label
            : string.IsNullOrWhiteSpace(name) ? null : name.Trim().TrimStart('<').TrimEnd('>');

    // GeoJSON names EPSG codes as URNs but still puts longitude first.
    public static string? FromGeoJsonMember(string? name)
        => CrsName.TryParse(name, out var crs) ? crs.Reference.CrsText : FromName(name);

    // RFC 7946 coordinates without a stated CRS are WGS 84, unless the request asked for another system.
    public static string? FromUnnamedGeoJson(string? requestedCrs)
        => string.IsNullOrWhiteSpace(requestedCrs) ||
           (CrsName.TryParse(requestedCrs, out var requested) && !requested.IsLatitudeFirst &&
            requested.Reference.IsEquivalentTo(HonuaSpatialReference.Wgs84))
            ? HonuaSpatialReference.Wgs84.Identifier
            : null;
}
