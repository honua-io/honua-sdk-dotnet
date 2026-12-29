// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Coverages.Models;
using Honua.Sdk.Coverages.Wcs;
using Honua.Sdk.Coverages.Wcs.Models;
using Honua.Sdk.Testing;
using Xunit;

namespace Honua.Sdk.Coverages.Tests;

public sealed class CrsSpellingTableTests
{
    private static readonly Dictionary<string, CrsWireForm> Requests = new()
    {
        ["OGC API Coverages CRS"] = CrsWireForm.AxisOrderPreservingUri,
        ["OGC API Coverages box CRS"] = CrsWireForm.AxisOrderPreservingUri,
        ["OGC API Coverages window output CRS"] = CrsWireForm.LongitudeFirstUri,
        ["OGC API Coverages window extent CRS"] = CrsWireForm.LongitudeFirstUri,
        ["WCS output CRS"] = CrsWireForm.AxisOrderPreservingUri,
        ["WCS subsetting CRS"] = CrsWireForm.AxisOrderPreservingUri,
        ["WCS box CRS"] = CrsWireForm.AxisOrderPreservingUri,
        ["WCS window output CRS"] = CrsWireForm.LongitudeFirstUri,
        ["WCS window extent CRS"] = CrsWireForm.LongitudeFirstUri,
    };

    public static TheoryData<string, string> RequestsAndSpellings() => CrsSpellingTable.ForEach(Requests.Keys);

    [Theory]
    [MemberData(nameof(RequestsAndSpellings))]
    public Task EverySpelling_IsSentAsTheSameCrsOrRefused(string request, string spelling)
        => CrsSpellingTable.AssertSentAsync(spelling, Requests[request], crs => SendAsync(request, crs));

    private static Task<string?> SendAsync(string request, string crs) => request switch
    {
        "OGC API Coverages CRS" => CrsSpellingTable.SentParameterAsync(
            "crs", http => Coverages(http).GetCoverageAsync("dem", new OgcCoverageRequest { Crs = crs })),
        "OGC API Coverages box CRS" => CrsSpellingTable.SentParameterAsync(
            "bbox-crs", http => Coverages(http).GetCoverageAsync("dem", new OgcCoverageRequest { Bbox = [1, 2, 3, 4], BboxCrs = crs })),
        "OGC API Coverages window output CRS" => CrsSpellingTable.SentParameterAsync(
            "crs", http => ReadWindowAsync(Coverages(http), BoxIn(null), crs)),
        "OGC API Coverages window extent CRS" => CrsSpellingTable.SentParameterAsync(
            "bbox-crs", http => ReadWindowAsync(Coverages(http), BoxIn(crs), outputCrs: null)),
        "WCS output CRS" => CrsSpellingTable.SentParameterAsync(
            "OUTPUTCRS", http => Wcs(http).GetCoverageAsync(new WcsGetCoverageRequest { ServiceId = "dem", CoverageId = "dem", OutputCrs = crs })),
        "WCS subsetting CRS" => CrsSpellingTable.SentParameterAsync(
            "SUBSETTINGCRS", http => Wcs(http).GetCoverageAsync(new WcsGetCoverageRequest { ServiceId = "dem", CoverageId = "dem", SubsettingCrs = crs })),
        "WCS box CRS" => CrsSpellingTable.SentParameterAsync(
            "BBOXCRS", http => Wcs(http).GetCoverageAsync(
                new WcsGetCoverageRequest { ServiceId = "dem", CoverageId = "dem", Bbox = [1, 2, 3, 4], BboxCrs = crs })),
        "WCS window output CRS" => CrsSpellingTable.SentParameterAsync(
            "OUTPUTCRS", http => ReadWindowAsync(Wcs(http), BoxIn(null), crs)),
        "WCS window extent CRS" => CrsSpellingTable.SentParameterAsync(
            "BBOXCRS", http => ReadWindowAsync(Wcs(http), BoxIn(crs), outputCrs: null)),
        _ => throw new InvalidOperationException($"No request is defined for {request}."),
    };

    private static HonuaOgcCoveragesClient Coverages(HttpClient http) => new(http, new HonuaCoveragesClientOptions());

    private static HonuaWcsClient Wcs(HttpClient http) => new(http, new HonuaWcsClientOptions());

    private static FeatureBoundingBox BoxIn(string? crs) => new FeatureBoundingBox { MinX = 1, MinY = 2, MaxX = 3, MaxY = 4, Crs = crs };

    private static async Task ReadWindowAsync(IHonuaRasterDataClient client, FeatureBoundingBox extent, string? outputCrs)
    {
        await using var window = await client.ReadWindowAsync(new RasterWindowReadRequest
        {
            Source = new SpatialDataSource { ServiceId = "dem", CollectionId = "dem" },
            Extent = extent,
            Width = 8,
            Height = 8,
            Format = RasterWindowFormat.GeoTiff,
            OutputSpatialReference = outputCrs,
        });
    }
}
