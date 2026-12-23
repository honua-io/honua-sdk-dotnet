// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.ImageServer;
using Honua.Sdk.GeoServices.MapServer;
using Honua.Sdk.Testing;

namespace Honua.Sdk.GeoServices.Tests;

public sealed class CrsSpellingTests
{
    private static readonly Dictionary<string, string[]> MisreadSpellings = new()
    {
        ["FeatureServer query output CRS"] =
        [
            .. CrsSpellings.UnknownNames,
            "http://www.opengis.net/gml/srs/epsg.xml#4326",
        ],
        ["FeatureServer query box CRS"] =
        [
            .. CrsSpellings.UnknownNames,
            "http://www.opengis.net/gml/srs/epsg.xml#4326",
        ],
        ["ImageServer window output CRS"] =
        [
            .. CrsSpellings.UnknownNames,
            "http://www.opengis.net/def/crs/EPSG/0/4326",
            "https://www.opengis.net/def/crs/EPSG/0/4326",
            "http://www.opengis.net/gml/srs/epsg.xml#4326",
            "CRS84",
            "OGC:CRS84",
            "urn:ogc:def:crs:OGC:1.3:CRS84",
            "http://www.opengis.net/def/crs/OGC/1.3/CRS84",
            "http://www.opengis.net/def/crs/EPSG/0/3857",
        ],
        ["ImageServer window extent CRS"] =
        [
            .. CrsSpellings.UnknownNames,
            "http://www.opengis.net/def/crs/EPSG/0/4326",
            "https://www.opengis.net/def/crs/EPSG/0/4326",
            "http://www.opengis.net/gml/srs/epsg.xml#4326",
            "CRS84",
            "OGC:CRS84",
            "urn:ogc:def:crs:OGC:1.3:CRS84",
            "http://www.opengis.net/def/crs/OGC/1.3/CRS84",
            "http://www.opengis.net/def/crs/EPSG/0/3857",
        ],
        ["MapServer export box CRS"] = CrsSpellings.UnknownNames,
        ["MapServer export image CRS"] = CrsSpellings.UnknownNames,
        ["MapServer identify CRS"] = CrsSpellings.UnknownNames,
        ["MapServer find output CRS"] = CrsSpellings.UnknownNames,
    };

    public static TheoryData<string, string> MethodsAndSpellings() => CrsSpellings.ForEach(
        "FeatureServer query output CRS",
        "FeatureServer query box CRS",
        "ImageServer window output CRS",
        "ImageServer window extent CRS",
        "MapServer export box CRS",
        "MapServer export image CRS",
        "MapServer identify CRS",
        "MapServer find output CRS");

    [Theory]
    [MemberData(nameof(MethodsAndSpellings))]
    public Task EverySpelling_MeansTheSameCrsOrIsRefused(string method, string spelling)
        => CrsSpellings.AssertResolvesAsync(
            spelling, MisreadSpellings.GetValueOrDefault(method, []), crs => SendAsync(method, crs));

    private static Task<string?> SendAsync(string method, string crs) => method switch
    {
        "FeatureServer query output CRS" => CrsSpellings.SentParameterAsync(
            "outSR", http => QueryFeaturesAsync(http, new FeatureQueryRequest { Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 }, OutputCrs = crs })),
        "FeatureServer query box CRS" => CrsSpellings.SentParameterAsync(
            "inSR", http => QueryFeaturesAsync(http, new FeatureQueryRequest { Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 }, Bbox = BoxIn(crs) })),
        "ImageServer window output CRS" => CrsSpellings.SentParameterAsync(
            "imageSR", http => ReadRasterAsync(http, BoxIn(null), crs)),
        "ImageServer window extent CRS" => CrsSpellings.SentParameterAsync(
            "bboxSR", http => ReadRasterAsync(http, BoxIn(crs), outputCrs: null)),
        "MapServer export box CRS" => CrsSpellings.SentParameterAsync(
            "bboxSR", http => new HonuaMapServerClient(http).ExportMapAsync(
                "parcels", new MapServerExportRequest { BoundingBox = "1,2,3,4", BoundingBoxCrs = crs })),
        "MapServer export image CRS" => CrsSpellings.SentParameterAsync(
            "imageSR", http => new HonuaMapServerClient(http).ExportMapAsync(
                "parcels", new MapServerExportRequest { BoundingBox = "1,2,3,4", ImageCrs = crs })),
        "MapServer identify CRS" => CrsSpellings.SentParameterAsync(
            "sr", http => new HonuaMapServerClient(http).IdentifyAsync(
                "parcels", new MapServerIdentifyRequest { Geometry = "1,2", MapExtent = "1,2,3,4", ImageDisplay = "8,8,96", Crs = crs })),
        "MapServer find output CRS" => CrsSpellings.SentParameterAsync(
            "sr", http => new HonuaMapServerClient(http).FindAsync(
                "parcels", new MapServerFindRequest { SearchText = "a", LayerIds = [0], OutputCrs = crs })),
        _ => throw new InvalidOperationException($"No request is defined for {method}."),
    };

    private static FeatureBoundingBox BoxIn(string? crs) => new FeatureBoundingBox { MinX = 1, MinY = 2, MaxX = 3, MaxY = 4, Crs = crs };

    private static Task QueryFeaturesAsync(HttpClient http, FeatureQueryRequest request)
        => ((IHonuaFeatureQueryClient)new HonuaFeatureServerClient(http)).QueryAsync(request);

    private static async Task ReadRasterAsync(HttpClient http, FeatureBoundingBox extent, string? outputCrs)
    {
        var client = new HonuaImageServerRasterDataClient(new HonuaImageServerClient(http));
        await using var window = await client.ReadWindowAsync(new RasterWindowReadRequest
        {
            Source = new SpatialDataSource { ServiceId = "dem" },
            Extent = extent,
            Width = 8,
            Height = 8,
            OutputSpatialReference = outputCrs,
        });
    }
}
