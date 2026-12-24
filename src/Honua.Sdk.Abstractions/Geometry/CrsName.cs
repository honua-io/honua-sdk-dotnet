// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Honua.Sdk.Geometry;

// A CRS as a request, response or file spells it. The spelling decides the axis order: URN and def/crs
// URI forms follow the authority; short codes, WKT and the OGC CRS84 family put longitude first.
internal sealed partial record CrsName(HonuaSpatialReference Reference)
{
    private const string EpsgAuthority = "EPSG";

    private static readonly Dictionary<string, (int EpsgCode, string Uri)> OgcLongitudeFirstNames =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["CRS84"] = (4326, Crs84Uri),
            ["84"] = (4326, Crs84Uri),
            ["CRS84h"] = (4979, "http://www.opengis.net/def/crs/OGC/0/CRS84h"),
            ["CRS83"] = (4269, "http://www.opengis.net/def/crs/OGC/1.3/CRS83"),
            ["83"] = (4269, "http://www.opengis.net/def/crs/OGC/1.3/CRS83"),
            ["CRS27"] = (4267, "http://www.opengis.net/def/crs/OGC/1.3/CRS27"),
            ["27"] = (4267, "http://www.opengis.net/def/crs/OGC/1.3/CRS27"),
        };

    public const string Crs84Uri = "http://www.opengis.net/def/crs/OGC/1.3/CRS84";

    public string? OgcLongitudeFirstUri { get; private init; }

    public bool FollowsAuthorityAxisOrder { get; private init; }

    // Latitude before longitude, or northing before easting.
    public bool IsNorthFirst => FollowsAuthorityAxisOrder && HasNorthFirstAuthorityOrder;

    public bool HasNorthFirstAuthorityOrder
        => EpsgAuthority.Equals(Reference.Authority, StringComparison.OrdinalIgnoreCase) &&
           Reference.Code is { } code &&
           (GeographicCrsCodes.IsLatitudeFirstInEpsg(code) || NorthingFirstCrsCodes.Contains(code));

    public static CrsName Parse(string value)
        => TryParse(value, out var name)
            ? name
            : throw new FormatException(DescribeUnknown(value));

    public static string DescribeUnknown(string value)
        => CompoundCodePattern().IsMatch(value.Trim()) || CompoundUrnPattern().IsMatch(value.Trim()) || CompoundUriPattern().IsMatch(value.Trim())
            ? $"'{value}' is a compound CRS name that cannot be read. A compound name holds exactly one horizontal CRS and then one vertical CRS with an EPSG code."
            : $"'{value}' is not a recognized CRS name. Use an EPSG code such as 'EPSG:4326', an OGC CRS URN or URI, or WKT.";

    public static bool TryParse(string? value, [NotNullWhen(true)] out CrsName? name)
    {
        name = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var text = Unwrap(value.Trim());
        name = ParseNumericCode(text)
            ?? ParseCompoundCode(text)
            ?? ParseShortForm(text)
            ?? ParseAuthorityForm(text)
            ?? ParseCompoundForm(text)
            ?? ParseWkt(text);
        return name is not null;
    }

    private static string Unwrap(string text)
        => (text[0], text[^1]) is ('<', '>') or ('[', ']') ? text[1..^1].Trim() : text;

    private static CrsName? ParseNumericCode(string text)
        => TryParseCode(text, out var code) ? new CrsName(HonuaSpatialReference.FromCrsCode(code)) : null;

    private static CrsName? ParseCompoundCode(string text)
        => CompoundCodePattern().Match(text) is { Success: true } match &&
           TryParseCode(match.Groups["horizontal"].Value, out var horizontal) &&
           TryParseCode(match.Groups["vertical"].Value, out var vertical) &&
           VerticalCrsCodes.Contains(vertical)
            ? new CrsName(HonuaSpatialReference.FromCrsCode(horizontal).WithVerticalWkid(vertical))
            : null;

    private static CrsName? ParseShortForm(string text)
    {
        if (OgcLongitudeFirstNames.ContainsKey(text))
        {
            return FromAuthority("OGC", text);
        }

        var match = ShortFormPattern().Match(text);
        return match.Success
            ? FromAuthority(match.Groups["authority"].Value, match.Groups["code"].Value)
            : null;
    }

    private static CrsName? ParseAuthorityForm(string text)
    {
        var match = UrnPattern().Match(text);
        match = match.Success ? match : DefinitionUriPattern().Match(text);
        if (!match.Success)
        {
            return null;
        }

        var name = FromAuthority(match.Groups["authority"].Value, match.Groups["code"].Value);
        return name is null ? null : name with { FollowsAuthorityAxisOrder = name.OgcLongitudeFirstUri is null };
    }

    private static CrsName? ParseCompoundForm(string text)
        => ReadComponentNames(text) is [var horizontalName, var verticalName] &&
           ParseAuthorityForm(horizontalName) is { } horizontal &&
           ParseAuthorityForm(verticalName)?.Reference is { Wkid: { } vertical } &&
           VerticalCrsCodes.Contains(vertical)
            ? new CrsName(horizontal.Reference.WithVerticalWkid(vertical)) { FollowsAuthorityAxisOrder = horizontal.FollowsAuthorityAxisOrder }
            : null;

    private static string[] ReadComponentNames(string text)
    {
        if (CompoundUrnPattern().Match(text) is { Success: true } urn)
        {
            return [.. urn.Groups["components"].Value.Split(',').Select(component => $"urn:ogc:def:{component}")];
        }

        var components = CompoundUriPattern().Match(text).Groups["components"].Value.Split('&').Order(StringComparer.Ordinal).ToArray();
        return components is [['1', '=', .. var horizontal], ['2', '=', .. var vertical]]
            ? [Uri.UnescapeDataString(horizontal), Uri.UnescapeDataString(vertical)]
            : [];
    }

    private static CrsName? FromAuthority(string authority, string code)
    {
        if (authority.ToUpperInvariant() is "OGC" or "CRS")
        {
            return OgcLongitudeFirstNames.TryGetValue(code, out var ogc)
                ? new CrsName(HonuaSpatialReference.FromWkid(ogc.EpsgCode)) { OgcLongitudeFirstUri = ogc.Uri }
                : null;
        }

        return TryParseCode(code, out var number)
            ? new CrsName(HonuaSpatialReference.FromNamedAuthority(authority, number))
            : null;
    }

    private static CrsName? ParseWkt(string text)
    {
        if (!WktPattern().IsMatch(text))
        {
            return null;
        }

        var identifier = WktRootIdentifierPattern().Match(text);
        return new CrsName(
            identifier.Success && TryParseCode(identifier.Groups["code"].Value, out var code)
                ? HonuaSpatialReference.FromWkt(text, identifier.Groups["authority"].Value, code)
                : HonuaSpatialReference.FromWkt(text));
    }

    private static bool TryParseCode(string text, out int code)
        => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out code) && code > 0;

    [GeneratedRegex("^EPSG:\\s*(?<horizontal>[0-9]+)\\+(?:EPSG:)?(?<vertical>[0-9]+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CompoundCodePattern();

    [GeneratedRegex(
        "^(?:(?<authority>[a-z][a-z0-9_-]*):\\s*|https?://www\\.opengis\\.net/gml/srs/(?<authority>[a-z]+)\\.xml#|https?://(?:www\\.)?spatialreference\\.org/ref/(?<authority>[a-z0-9-]+)/|https?://(?<authority>epsg)\\.io/)(?<code>[0-9a-z]+)/?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ShortFormPattern();

    [GeneratedRegex(
        "^urn:(?:x-)?ogc:def:crs:(?<authority>[a-z0-9_-]+):(?:[^:]*:)?(?<code>[0-9a-z]+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UrnPattern();

    [GeneratedRegex(
        "^https?://[^/]+/(?:[^?#]*/)?def/crs/(?<authority>[^/]+)/[^/]+/(?<code>[0-9a-z]+)/?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DefinitionUriPattern();

    [GeneratedRegex("^urn:(?:x-)?ogc:def:crs,(?<components>.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CompoundUrnPattern();

    [GeneratedRegex(
        "^https?://[^/]+/(?:[^?#]*/)?def/crs-compound/?\\?(?<components>.+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CompoundUriPattern();

    [GeneratedRegex(
        "^(?:GEOGCS|PROJCS|GEOCCS|COMPD_CS|LOCAL_CS|VERT_CS|FITTED_CS|(?:GEOD|GEODETIC|GEOG|GEOGRAPHIC|PROJ|PROJECTED|DERIVEDPROJ|COMPOUND|BOUND|ENG|ENGINEERING|VERT|VERTICAL)CRS)\\s*[\\[(].*[\\])]$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline)]
    private static partial Regex WktPattern();

    [GeneratedRegex(
        "(?:AUTHORITY|ID)\\s*[\\[(]\\s*\"(?<authority>[^\"]+)\"\\s*,\\s*\"?(?<code>[0-9]+)\"?\\s*[\\])]\\s*[\\])]$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WktRootIdentifierPattern();
}
