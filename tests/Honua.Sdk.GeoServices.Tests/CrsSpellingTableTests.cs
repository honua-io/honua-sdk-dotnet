// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.ImageServer;
using Honua.Sdk.GeoServices.MapServer;
using Honua.Sdk.Testing;

namespace Honua.Sdk.GeoServices.Tests;

public sealed class CrsSpellingTableTests
{
    private static readonly Dictionary<string, CrsWireForm> Requests = new()
    {
        ["FeatureServer query output CRS"] = CrsWireForm.NumericCode,
        ["FeatureServer query box CRS"] = CrsWireForm.NumericCode,
        ["ImageServer window output CRS"] = CrsWireForm.NumericCode,
        ["ImageServer window extent CRS"] = CrsWireForm.NumericCode,
        ["MapServer export box CRS"] = CrsWireForm.NumericCode,
        ["MapServer export image CRS"] = CrsWireForm.NumericCode,
        ["MapServer identify CRS"] = CrsWireForm.NumericCode,
        ["MapServer find output CRS"] = CrsWireForm.NumericCode,
    };

    public static TheoryData<string, string> RequestsAndSpellings() => CrsSpellingTable.ForEach(Requests.Keys);

    [Theory]
    [MemberData(nameof(RequestsAndSpellings))]
    public Task EverySpelling_IsSentAsTheSameCrsOrRefused(string request, string spelling)
        => CrsSpellingTable.AssertSentAsync(spelling, Requests[request], crs => SendAsync(request, crs));

    private static Task<string?> SendAsync(string request, string crs) => request switch
    {
        "FeatureServer query output CRS" => CrsSpellingTable.SentParameterAsync(
            "outSR", http => QueryFeaturesAsync(http, new FeatureQueryRequest { Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 }, OutputCrs = crs })),
        "FeatureServer query box CRS" => CrsSpellingTable.SentParameterAsync(
            "inSR", http => QueryFeaturesAsync(http, new FeatureQueryRequest { Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 }, Bbox = BoxIn(crs) })),
        "ImageServer window output CRS" => CrsSpellingTable.SentParameterAsync(
            "imageSR", http => ReadRasterAsync(http, BoxIn(null), crs)),
        "ImageServer window extent CRS" => CrsSpellingTable.SentParameterAsync(
            "bboxSR", http => ReadRasterAsync(http, BoxIn(crs), outputCrs: null)),
        "MapServer export box CRS" => CrsSpellingTable.SentParameterAsync(
            "bboxSR", http => new HonuaMapServerClient(http).ExportMapAsync(
                "parcels", new MapServerExportRequest { BoundingBox = "1,2,3,4", BoundingBoxCrs = crs })),
        "MapServer export image CRS" => CrsSpellingTable.SentParameterAsync(
            "imageSR", http => new HonuaMapServerClient(http).ExportMapAsync(
                "parcels", new MapServerExportRequest { BoundingBox = "1,2,3,4", ImageCrs = crs })),
        "MapServer identify CRS" => CrsSpellingTable.SentParameterAsync(
            "sr", http => new HonuaMapServerClient(http).IdentifyAsync(
                "parcels", new MapServerIdentifyRequest { Geometry = "1,2", MapExtent = "1,2,3,4", ImageDisplay = "8,8,96", Crs = crs })),
        "MapServer find output CRS" => CrsSpellingTable.SentParameterAsync(
            "sr", http => new HonuaMapServerClient(http).FindAsync(
                "parcels", new MapServerFindRequest { SearchText = "a", LayerIds = [0], OutputCrs = crs })),
        _ => throw new InvalidOperationException($"No request is defined for {request}."),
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
