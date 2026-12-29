// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;

namespace Honua.Sdk.Geometry;

// Writes a caller's CRS name in the one form each protocol accepts, or refuses it before a request is sent.
internal static class CrsRequestText
{
    public static HonuaSpatialReference? Read(string? crs) => ReadOptional(crs)?.Reference;

    public static int? ToWkid(string? crs)
        => ReadOptional(crs) is not { } name
            ? null
            : name.Reference is { EpsgOrEsriCode: { } code, VcsWkid: null }
                ? code
                : throw new NotSupportedException(
                    $"CRS '{crs}' cannot be sent as one numeric code. Use a CRS that has an EPSG code, such as 'EPSG:4326'.");

    public static string? ToWkidText(string? crs) => ToWkid(crs)?.ToString(CultureInfo.InvariantCulture);

    public static string? ToShortCode(string? crs)
        => ToWkid(crs) is { } code ? HonuaSpatialReference.FromWkid(code).Identifier : null;

    // WMS 1.1.1 boxes put longitude first in every CRS.
    public static string? ToLongitudeFirstShortCode(string? crs)
        => ReadOptional(crs) is { IsNorthFirst: true }
            ? throw new NotSupportedException(
                $"CRS '{crs}' orders latitude or northing first, but WMS 1.1.1 boxes put longitude or easting first. Use a short code such as 'EPSG:4326'.")
            : ToShortCode(crs);

    // WMS 1.3.0 boxes follow the CRS definition, so a short EPSG code there keeps the axis order of its authority.
    public static string? ToWms130Code(string? crs)
        => ReadOptional(crs) is not { OgcLongitudeFirstUri: not null } name
            ? ToShortCode(crs)
            : name.Reference.EpsgOrEsriCode switch
            {
                4326 => "CRS:84",
                4269 => "CRS:83",
                4267 => "CRS:27",
                _ => throw new NotSupportedException($"CRS '{crs}' has no WMS code. Use 'CRS:84' for longitude-first WGS 84."),
            };

    // Keeps the axis order of the caller's spelling, for requests whose coordinates are sent as given.
    public static string? ToOgcUri(string? crs)
        => ReadOptional(crs) is not { } name
            ? null
            : name.IsNorthFirst ? AuthorityUri(name, crs) : LongitudeFirstUri(name, crs);

    // For requests whose coordinates always put longitude first, whatever the spelling.
    public static string? ToLongitudeFirstOgcUri(string? crs)
        => ReadOptional(crs) is not { } name ? null : LongitudeFirstUri(name, crs);

    // For coordinates that the client puts in the order of the URI it sends, or reads in the order the server states.
    public static string? ToOgcUriOfEitherOrder(string? crs)
        => ReadOptional(crs) is not { } name ? null : KnownLongitudeFirstUri(name) ?? AuthorityUri(name, crs);

    public static bool AsksForNorthFirst(string? crs) => CrsName.TryParse(ToOgcUriOfEitherOrder(crs), out var name) && name.IsNorthFirst;

    private static string? KnownLongitudeFirstUri(CrsName name)
        => name.OgcLongitudeFirstUri ??
           (name.Reference.VcsWkid is null && name.Reference.IsEquivalentTo(HonuaSpatialReference.Wgs84) ? CrsName.Crs84Uri : null);

    private static string LongitudeFirstUri(CrsName name, string? crs)
    {
        if (KnownLongitudeFirstUri(name) is { } uri)
        {
            return uri;
        }

        return !name.HasNorthFirstAuthorityOrder
            ? AuthorityUri(name, crs)
            : throw new NotSupportedException(
                $"CRS '{crs}' orders latitude or northing first in OGC requests, but these coordinates put longitude or easting first. " +
                "Request EPSG:4326 (sent as CRS84) or a CRS whose authority puts longitude or easting first.");
    }

    private static string AuthorityUri(CrsName name, string? crs)
        => name.Reference is { VcsWkid: null } reference && reference.ToOgcCrsIdentifier() is { } uri
            ? uri
            : throw new NotSupportedException(
                $"CRS '{crs}' has no OGC identifier. Use a CRS that has an EPSG code, such as 'EPSG:4326'.");

    private static CrsName? ReadOptional(string? crs)
    {
        if (string.IsNullOrWhiteSpace(crs))
        {
            return null;
        }

        return CrsName.TryParse(crs, out var name)
            ? name
            : throw new ArgumentException(CrsName.DescribeUnknown(crs), nameof(crs));
    }
}
