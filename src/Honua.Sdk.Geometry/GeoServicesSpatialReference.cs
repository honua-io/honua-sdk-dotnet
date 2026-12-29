// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;

namespace Honua.Sdk.Geometry;

internal static class GeoServicesSpatialReference
{
    public static HonuaSpatialReference? Read(JsonElement spatialReference)
    {
        if (spatialReference.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var latestWkid = ReadPositiveCode(spatialReference, "latestWkid");
        if ((ReadPositiveCode(spatialReference, "wkid") ?? latestWkid) is { } wkid)
        {
            return HonuaSpatialReference.FromWkid(wkid, latestWkid);
        }

        return spatialReference.TryGetProperty("wkt", out var wkt) &&
            wkt.ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(wkt.GetString())
                ? HonuaSpatialReference.FromWkt(wkt.GetString()!)
                : null;
    }

    private static int? ReadPositiveCode(JsonElement reference, string name)
    {
        if (!reference.TryGetProperty(name, out var value))
        {
            return null;
        }

        var code = value.ValueKind switch
        {
            JsonValueKind.Number when value.TryGetInt32(out var number) => number,
            JsonValueKind.String when int.TryParse(
                value.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => 0,
        };
        return code > 0 ? code : null;
    }
}
