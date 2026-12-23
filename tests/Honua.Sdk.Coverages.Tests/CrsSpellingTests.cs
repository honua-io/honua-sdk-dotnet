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

public sealed class CrsSpellingTests
{
    private static readonly Dictionary<string, CrsMisread[]> Misreads = new()
    {
        ["OGC API Coverages CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["OGC API Coverages box CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["OGC API Coverages window output CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["OGC API Coverages window extent CRS"] = CrsSpellings.SentWithoutLongitudeFirst,
        ["WCS output CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["WCS subsetting CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["WCS box CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["WCS window output CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["WCS window extent CRS"] = CrsSpellings.SentWithoutLongitudeFirst,
    };

    public static TheoryData<string, string> MethodsAndSpellings() => CrsSpellings.ForEach(
        "OGC API Coverages CRS",
        "OGC API Coverages box CRS",
        "OGC API Coverages window output CRS",
        "OGC API Coverages window extent CRS",
        "WCS output CRS",
        "WCS subsetting CRS",
        "WCS box CRS",
        "WCS window output CRS",
        "WCS window extent CRS");

    [Theory]
    [MemberData(nameof(MethodsAndSpellings))]
    public Task EverySpelling_MeansTheSameCrsOrIsRefused(string method, string spelling)
        => CrsSpellings.AssertResolvesAsync(
            spelling, Misreads.GetValueOrDefault(method, []), crs => SendAsync(method, crs));

    private static Task<string?> SendAsync(string method, string crs) => method switch
    {
        "OGC API Coverages CRS" => CrsSpellings.SentParameterAsync(
            "crs", http => Coverages(http).GetCoverageAsync("dem", new OgcCoverageRequest { Crs = crs })),
        "OGC API Coverages box CRS" => CrsSpellings.SentParameterAsync(
            "bbox-crs", http => Coverages(http).GetCoverageAsync("dem", new OgcCoverageRequest { Bbox = [1, 2, 3, 4], BboxCrs = crs })),
        "OGC API Coverages window output CRS" => CrsSpellings.SentParameterAsync(
            "crs", http => ReadWindowAsync(Coverages(http), BoxIn(null), crs)),
        "OGC API Coverages window extent CRS" => CrsSpellings.RequireLongitudeFirstAsync(CrsSpellings.SentParameterAsync(
            "bbox-crs", http => ReadWindowAsync(Coverages(http), BoxIn(crs), outputCrs: null))),
        "WCS output CRS" => CrsSpellings.SentParameterAsync(
            "OUTPUTCRS", http => Wcs(http).GetCoverageAsync(new WcsGetCoverageRequest { ServiceId = "dem", CoverageId = "dem", OutputCrs = crs })),
        "WCS subsetting CRS" => CrsSpellings.SentParameterAsync(
            "SUBSETTINGCRS", http => Wcs(http).GetCoverageAsync(new WcsGetCoverageRequest { ServiceId = "dem", CoverageId = "dem", SubsettingCrs = crs })),
        "WCS box CRS" => CrsSpellings.SentParameterAsync(
            "BBOXCRS", http => Wcs(http).GetCoverageAsync(
                new WcsGetCoverageRequest { ServiceId = "dem", CoverageId = "dem", Bbox = [1, 2, 3, 4], BboxCrs = crs })),
        "WCS window output CRS" => CrsSpellings.SentParameterAsync(
            "OUTPUTCRS", http => ReadWindowAsync(Wcs(http), BoxIn(null), crs)),
        "WCS window extent CRS" => CrsSpellings.RequireLongitudeFirstAsync(CrsSpellings.SentParameterAsync(
            "BBOXCRS", http => ReadWindowAsync(Wcs(http), BoxIn(crs), outputCrs: null))),
        _ => throw new InvalidOperationException($"No request is defined for {method}."),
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
