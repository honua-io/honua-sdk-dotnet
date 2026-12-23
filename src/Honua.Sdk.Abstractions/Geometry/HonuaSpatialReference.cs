// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Honua.Sdk.Geometry;

/// <summary>
/// Represents a spatial reference by WKID, authority/code, or WKT.
/// </summary>
public sealed partial record HonuaSpatialReference
{
    private const string EpsgAuthority = "EPSG";
    private const string EsriAuthority = "ESRI";
    private const int WebMercatorCode = 3857;

    private HonuaSpatialReference(
        string? authority,
        int? code,
        int? wkid,
        int? latestWkid,
        string? wkt)
    {
        Authority = authority;
        Code = code;
        Wkid = wkid;
        LatestWkid = latestWkid;
        Wkt = wkt;
    }

    /// <summary>
    /// Gets the WGS84 longitude/latitude spatial reference.
    /// </summary>
    public static HonuaSpatialReference Wgs84 { get; } = FromWkid(4326);

    /// <summary>
    /// Gets the Web Mercator spatial reference.
    /// </summary>
    public static HonuaSpatialReference WebMercator { get; } = FromWkid(WebMercatorCode);

    /// <summary>
    /// Gets the spatial reference authority, such as EPSG.
    /// </summary>
    public string? Authority { get; }

    /// <summary>
    /// Gets the authority code.
    /// </summary>
    public int? Code { get; }

    /// <summary>
    /// Gets the well-known ID when one is available.
    /// </summary>
    public int? Wkid { get; }

    /// <summary>
    /// Gets the latest well-known ID when one is available.
    /// </summary>
    public int? LatestWkid { get; }

    /// <summary>
    /// Gets the Well-Known Text definition when one is available.
    /// </summary>
    public string? Wkt { get; }

    /// <summary>Gets the vertical coordinate system WKID when one is available.</summary>
    public int? VcsWkid { get; private init; }

    /// <summary>Gets the latest vertical coordinate system WKID when one is available.</summary>
    public int? LatestVcsWkid { get; private init; }

    /// <summary>
    /// Gets the stable display identifier for the spatial reference.
    /// </summary>
    public string Identifier
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Authority) && Code is int code)
            {
                return VcsWkid is int vertical
                    ? string.Create(CultureInfo.InvariantCulture, $"{Authority}:{code}+{vertical}")
                    : string.Create(CultureInfo.InvariantCulture, $"{Authority}:{code}");
            }

            if (Wkid is int wkid)
            {
                return string.Create(CultureInfo.InvariantCulture, $"WKID:{wkid}");
            }

            return string.IsNullOrWhiteSpace(Wkt) ? "UNKNOWN" : "WKT";
        }
    }

    /// <summary>
    /// Gets a value indicating whether coordinates in this spatial reference are angles instead of planar distances.
    /// </summary>
    public bool IsGeographic
        => (EpsgOrEsriCode is int code && GeographicCrsCodes.Contains(code)) ||
           (Wkt is not null && GeographicWktPattern().IsMatch(Wkt));

    internal int? EpsgOrEsriCode => LatestWkid ?? Wkid;

    internal string? CrsText => Code is null ? Wkt : Identifier;

    /// <summary>
    /// Creates a spatial reference from a well-known ID.
    /// </summary>
    public static HonuaSpatialReference FromWkid(int wkid, int? latestWkid = null)
    {
        if (wkid <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(wkid), wkid, "WKID must be greater than zero.");
        }

        if (latestWkid is <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(latestWkid),
                latestWkid,
                "Latest WKID must be greater than zero.");
        }

        var latest = latestWkid ?? ResolveWebMercatorAlias(wkid);
        return new HonuaSpatialReference(IsEsriCode(latest) ? EsriAuthority : EpsgAuthority, latest, wkid, latest, null);
    }

    internal static string? LabelFor(int? wkid, int? latestWkid = null)
        => latestWkid > 0 ? FromWkid(latestWkid.Value).Identifier
            : wkid > 0 ? FromWkid(wkid.Value).Identifier
            : null;

    internal static HonuaSpatialReference FromCrsCode(int code) => FromWkid(ResolveWebMercatorAlias(code));

    internal static HonuaSpatialReference FromNamedAuthority(string authority, int code)
        => authority.ToUpperInvariant() is EpsgAuthority or EsriAuthority or "WKID"
            ? FromCrsCode(code)
            : FromAuthorityCode(authority, code);

    /// <summary>
    /// Creates a spatial reference from an authority/code pair.
    /// </summary>
    public static HonuaSpatialReference FromAuthorityCode(string authority, int code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(authority);
        if (code <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(code), code, "Authority code must be greater than zero.");
        }

        var normalizedAuthority = authority.Trim();
        return HasWellKnownIds(normalizedAuthority)
            ? FromWkid(code)
            : new HonuaSpatialReference(normalizedAuthority, code, null, null, null);
    }

    /// <summary>
    /// Creates a spatial reference from Well-Known Text.
    /// </summary>
    public static HonuaSpatialReference FromWkt(string wkt, string? authority = null, int? code = null)
    {
        return FromWktWithLatestWkid(wkt, authority, code, latestWkid: null);
    }

    internal static HonuaSpatialReference FromWktWithLatestWkid(
        string wkt,
        string? authority,
        int? code,
        int? latestWkid)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(wkt);
        if (authority is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(authority);
        }

        if (code is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(code), code, "Authority code must be greater than zero.");
        }

        if (latestWkid is <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(latestWkid),
                latestWkid,
                "Latest WKID must be greater than zero.");
        }

        var normalizedAuthority = authority?.Trim();
        var wkid = normalizedAuthority is not null && HasWellKnownIds(normalizedAuthority) ? code : null;
        var latest = latestWkid ?? (wkid is int known ? ResolveWebMercatorAlias(known) : null);
        return new HonuaSpatialReference(normalizedAuthority, code, wkid, latest, wkt.Trim());
    }

    /// <summary>Returns a copy of this spatial reference with the specified vertical coordinate system WKID.</summary>
    public HonuaSpatialReference WithVerticalWkid(int vcsWkid, int? latestVcsWkid = null)
    {
        if (vcsWkid <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(vcsWkid), vcsWkid, "Vertical WKID must be greater than zero.");
        }

        if (latestVcsWkid is <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(latestVcsWkid),
                latestVcsWkid,
                "Latest vertical WKID must be greater than zero.");
        }

        return this with
        {
            VcsWkid = vcsWkid,
            LatestVcsWkid = latestVcsWkid ?? vcsWkid,
        };
    }

    /// <summary>
    /// Parses an EPSG or WKID code, an authority code, an OGC URN or URI, CRS84 or WKT.
    /// </summary>
    public static HonuaSpatialReference Parse(string value) => CrsName.Parse(value).Reference;

    /// <summary>
    /// Tries to parse an EPSG or WKID code, an authority code, an OGC URN or URI, CRS84 or WKT.
    /// </summary>
    public static bool TryParse(
        string? value,
        [NotNullWhen(true)] out HonuaSpatialReference? spatialReference)
    {
        spatialReference = CrsName.TryParse(value, out var name) ? name.Reference : null;
        return spatialReference is not null;
    }

    /// <summary>
    /// Determines whether another spatial reference names the same CRS, by current or latest code, authority code or WKT.
    /// </summary>
    public bool IsEquivalentTo(HonuaSpatialReference? other)
    {
        if (other is null)
        {
            return false;
        }

        if (EpsgOrEsriCode is not null && other.EpsgOrEsriCode is not null)
        {
            return SharesCode(other.Wkid) || SharesCode(other.LatestWkid);
        }

        if (Code is int code && other.Code is int otherCode)
        {
            return code == otherCode && string.Equals(Authority, other.Authority, StringComparison.OrdinalIgnoreCase);
        }

        return Wkt is not null && string.Equals(Wkt, other.Wkt, StringComparison.Ordinal);
    }

    /// <summary>
    /// Converts the spatial reference to an OGC CRS identifier when an authority/code pair is available.
    /// </summary>
    public string? ToOgcCrsIdentifier()
    {
        return !string.IsNullOrWhiteSpace(Authority) && Code is int code
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"http://www.opengis.net/def/crs/{Authority}/0/{code}")
            : null;
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return Identifier;
    }

    private bool SharesCode(int? code) => code is not null && (code == Wkid || code == LatestWkid);

    private static bool HasWellKnownIds(string authority)
        => authority.Equals(EpsgAuthority, StringComparison.OrdinalIgnoreCase) ||
           authority.Equals(EsriAuthority, StringComparison.OrdinalIgnoreCase);

    private static int ResolveWebMercatorAlias(int code)
        => code is 102100 or 102113 or 900913 or 3785 ? WebMercatorCode : code;

    // EPSG assigns no codes in these ranges.
    private static bool IsEsriCode(int code)
        => code is (>= 37000 and <= 39999) or (>= 53000 and <= 54999) or (>= 102000 and <= 104999);

    [GeneratedRegex(
        "^(?:(?:GEOGCS|GEOG(?:RAPHIC)?CRS|GEOD(?:ETIC)?CRS(?!.*\\bCS\\s*[\\[(]\\s*Cartesian))\\s*[\\[(]|(?:COMPD_CS|COMPOUNDCRS|BOUNDCRS)(?!.*PROJ(?:ECTED)?C(?:S|RS)\\s*[\\[(]).*GEO(?:G|D))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex GeographicWktPattern();
}
