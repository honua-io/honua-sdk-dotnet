// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Geometry;

namespace Honua.Sdk.Processes;

/// <summary>Typed coordinate reference system handle for vector geoprocessing inputs and chains.</summary>
public sealed record HonuaCrsReference
{
    private HonuaCrsReference(int? srid, string code)
    {
        Srid = srid;
        Code = code;
    }

    /// <summary>Positive numeric spatial reference identifier, when known.</summary>
    public int? Srid { get; }

    /// <summary>Authority-qualified CRS identifier such as EPSG:4326.</summary>
    public string? AuthorityCode => Code;

    /// <summary>Canonical string representation for wire parameters.</summary>
    public string Code { get; }

    /// <summary>Creates a CRS reference from a positive EPSG integer code.</summary>
    public static HonuaCrsReference FromEpsg(int code)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(code, 0);
        return FromSpatialReference(HonuaSpatialReference.FromCrsCode(code));
    }

    /// <summary>Creates a CRS reference from an authority code such as EPSG:4326 or OGC:CRS84.</summary>
    public static HonuaCrsReference FromCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return HonuaSpatialReference.TryParse(code, out var reference) && reference is { Code: not null, VcsWkid: null }
            ? FromSpatialReference(reference)
            : throw new ArgumentException(
                $"'{code}' is not a CRS with one authority code. Use a code such as 'EPSG:4326'.", nameof(code));
    }

    /// <summary>Returns the numeric SRID formatted with invariant culture.</summary>
    public string ToSridString()
    {
        if (!Srid.HasValue)
        {
            throw new InvalidOperationException($"CRS '{Code}' does not carry a numeric SRID.");
        }

        return Srid.Value.ToString(CultureInfo.InvariantCulture);
    }

    private static HonuaCrsReference FromSpatialReference(HonuaSpatialReference reference)
        => new(reference.EpsgOrEsriCode, reference.Identifier);
}
