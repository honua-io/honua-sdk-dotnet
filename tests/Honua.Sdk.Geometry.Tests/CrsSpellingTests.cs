// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.Testing;

namespace Honua.Sdk.Geometry.Tests;

public sealed class CrsSpellingTests
{
    private static readonly Dictionary<string, string[]> MisreadSpellings = new()
    {
        ["HonuaSpatialReference.TryParse"] =
        [
            "urn:x-ogc:def:crs:EPSG:4326",
            "http://www.opengis.net/gml/srs/epsg.xml#4326",
            "CRS84",
            "OGC:CRS84",
            "urn:ogc:def:crs:OGC:1.3:CRS84",
            "http://www.opengis.net/def/crs/OGC/1.3/CRS84",
        ],
        ["GML srsName"] =
        [
            .. CrsSpellings.UnknownNames,
            "CRS84",
            "OGC:CRS84",
            "urn:ogc:def:crs:OGC:1.3:CRS84",
            "http://www.opengis.net/def/crs/OGC/1.3/CRS84",
        ],
        ["GeoJSON crs name"] =
        [
            .. CrsSpellings.UnknownNames,
            "3857",
            "EPSG:3857",
            "urn:ogc:def:crs:EPSG::3857",
            "http://www.opengis.net/def/crs/EPSG/0/3857",
            "102100",
            "EPSG:102100",
        ],
    };

    public static TheoryData<string, string> MethodsAndSpellings() => CrsSpellings.ForEach(
        "HonuaSpatialReference.TryParse",
        "GML srsName",
        "GeoJSON crs name");

    [Theory]
    [MemberData(nameof(MethodsAndSpellings))]
    public Task EverySpelling_MeansTheSameCrsOrIsRefused(string method, string spelling)
        => CrsSpellings.AssertResolvesAsync(
            spelling, MisreadSpellings.GetValueOrDefault(method, []), crs => SendAsync(method, crs));

    private static Task<string?> SendAsync(string method, string crs) => method switch
    {
        "HonuaSpatialReference.TryParse" => Task.FromResult(ParseSpatialReference(crs)),
        "GML srsName" => ReadPointSridAsync(GmlPoint(crs), VectorPayloadFormat.Gml),
        "GeoJSON crs name" => ReadPointSridAsync(GeoJsonPoint(crs), VectorPayloadFormat.GeoJson),
        _ => throw new InvalidOperationException($"No request is defined for {method}."),
    };

    private static string? ParseSpatialReference(string crs)
        => HonuaSpatialReference.TryParse(crs, out var reference)
            ? reference.Wkid?.ToString()
            : throw new FormatException($"'{crs}' is not a CRS.");

    private static async Task<string?> ReadPointSridAsync(string payload, VectorPayloadFormat format)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
        var features = await VectorPayloadReaders.ReadAsync(stream, format);
        var srid = Assert.Single(features.Features).Geometry!.SRID;
        return srid > 0 ? srid.ToString() : null;
    }

    private static string GmlPoint(string crs)
        => $"""<gml:Point xmlns:gml="http://www.opengis.net/gml/3.2" srsName="{crs}"><gml:pos>1 2</gml:pos></gml:Point>""";

    private static string GeoJsonPoint(string crs) => $$$"""
        {
          "type": "Feature",
          "crs": { "type": "name", "properties": { "name": "{{{crs}}}" } },
          "properties": {},
          "geometry": { "type": "Point", "coordinates": [1, 2] }
        }
        """;
}
