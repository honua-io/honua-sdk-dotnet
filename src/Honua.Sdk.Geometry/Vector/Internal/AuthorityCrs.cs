// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry.Vector.Internal;

// The CRS of a file whose metadata stores the authority and the code separately.
internal static class AuthorityCrs
{
    public static (string Label, int? Srid) Resolve(string? authority, string code)
    {
        var isNamedCode = string.IsNullOrWhiteSpace(authority) && !code.All(char.IsAsciiDigit);
        var label = isNamedCode ? code : $"{(string.IsNullOrWhiteSpace(authority) ? "EPSG" : authority)}:{code}";
        return (label, HonuaSpatialReference.TryParse(label, out var reference) ? reference.EpsgOrEsriCode : null);
    }
}
