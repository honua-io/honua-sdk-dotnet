// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;

namespace Honua.Sdk.Processes;

/// <summary>Typed coordinate reference system handle for vector geoprocessing inputs and chains.</summary>
public sealed record HonuaCrsReference
{
    private HonuaCrsReference(int? srid, string? authorityCode)
    {
        Srid = srid;
        AuthorityCode = authorityCode;
    }

    /// <summary>Positive numeric spatial reference identifier, when known.</summary>
    public int? Srid { get; }

    /// <summary>Authority-qualified CRS identifier such as EPSG:4326.</summary>
    public string? AuthorityCode { get; }

    /// <summary>Canonical string representation for wire parameters.</summary>
    public string Code => AuthorityCode ?? $"EPSG:{Srid!.Value.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Creates a CRS reference from a positive EPSG integer code.</summary>
    public static HonuaCrsReference FromEpsg(int code)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(code, 0);
        return new HonuaCrsReference(code, $"EPSG:{code.ToString(CultureInfo.InvariantCulture)}");
    }

    /// <summary>Creates a CRS reference from an authority code such as EPSG:4326 or OGC:CRS84.</summary>
    public static HonuaCrsReference FromCode(string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        var trimmed = code.Trim();
        var srid = TryParseEpsg(trimmed);
        if (srid.HasValue)
        {
            return new HonuaCrsReference(srid.Value, $"EPSG:{srid.Value.ToString(CultureInfo.InvariantCulture)}");
        }

        return new HonuaCrsReference(null, trimmed);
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

    private static int? TryParseEpsg(string code)
    {
        if (!code.StartsWith("EPSG:", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var suffix = code.AsSpan(5);
        if (!int.TryParse(suffix, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) || parsed <= 0)
        {
            throw new ArgumentException($"EPSG authority code '{code}' must end with a positive integer.", nameof(code));
        }

        return parsed;
    }
}
