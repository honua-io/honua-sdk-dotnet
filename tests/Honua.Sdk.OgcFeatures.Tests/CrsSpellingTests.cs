// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Maps;
using Honua.Sdk.OgcFeatures.Maps.Models;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.OgcFeatures.Streaming;
using Honua.Sdk.OgcFeatures.Wms;
using Honua.Sdk.Testing;

namespace Honua.Sdk.OgcFeatures.Tests;

public sealed class CrsSpellingTests
{
    private static readonly CrsMisread[] MisreadByFeatureQuery =
    [
        .. CrsSpellings.UnknownNamesSentAsText,
        new("the text 'latitude-first urn:x-ogc:def:crs:EPSG:4326'", "urn:x-ogc:def:crs:EPSG:4326"),
    ];

    private static readonly Dictionary<string, CrsMisread[]> Misreads = new()
    {
        ["OGC API Features query output CRS"] = MisreadByFeatureQuery,
        ["OGC API Features query box CRS"] = MisreadByFeatureQuery,
        ["OGC API Features items CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["OGC API Features items box CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["OGC API Features items filter CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["OGC API Maps CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["OGC API Maps box CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["WMS map CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["Feature stream box CRS"] = CrsSpellings.SentWithoutLongitudeFirst,
    };

    public static TheoryData<string, string> MethodsAndSpellings() => CrsSpellings.ForEach(
        "OGC API Features query output CRS",
        "OGC API Features query box CRS",
        "OGC API Features items CRS",
        "OGC API Features items box CRS",
        "OGC API Features items filter CRS",
        "OGC API Maps CRS",
        "OGC API Maps box CRS",
        "WMS map CRS",
        "Feature stream box CRS");

    [Theory]
    [MemberData(nameof(MethodsAndSpellings))]
    public Task EverySpelling_MeansTheSameCrsOrIsRefused(string method, string spelling)
        => CrsSpellings.AssertResolvesAsync(
            spelling, Misreads.GetValueOrDefault(method, []), crs => SendAsync(method, crs));

    private static Task<string?> SendAsync(string method, string crs) => method switch
    {
        "OGC API Features query output CRS" => CrsSpellings.RequireLongitudeFirstAsync(CrsSpellings.SentParameterAsync(
            "crs", http => QueryAsync(http, new FeatureQueryRequest { Source = new FeatureSource { CollectionId = "parcels" }, OutputCrs = crs }))),
        "OGC API Features query box CRS" => CrsSpellings.RequireLongitudeFirstAsync(CrsSpellings.SentParameterAsync(
            "bbox-crs", http => QueryAsync(http, new FeatureQueryRequest { Source = new FeatureSource { CollectionId = "parcels" }, Bbox = BoxIn(crs) }))),
        "OGC API Features items CRS" => CrsSpellings.SentParameterAsync(
            "crs", http => new HonuaOgcFeaturesClient(http).GetItemsAsync("parcels", new OgcItemsParams { Crs = crs })),
        "OGC API Features items box CRS" => CrsSpellings.SentParameterAsync(
            "bbox-crs", http => new HonuaOgcFeaturesClient(http).GetItemsAsync("parcels", new OgcItemsParams { BboxCrs = crs })),
        "OGC API Features items filter CRS" => CrsSpellings.SentParameterAsync(
            "filter-crs", http => new HonuaOgcFeaturesClient(http).GetItemsAsync("parcels", new OgcItemsParams { FilterCrs = crs })),
        "OGC API Maps CRS" => CrsSpellings.SentParameterAsync(
            "crs", http => new HonuaOgcMapsClient(http).GetMapAsync(new OgcMapRequest { Crs = crs })),
        "OGC API Maps box CRS" => CrsSpellings.SentParameterAsync(
            "bbox-crs", http => new HonuaOgcMapsClient(http).GetMapAsync(new OgcMapRequest { BboxCrs = crs })),
        "WMS map CRS" => CrsSpellings.SentParameterAsync(
            "CRS", http => new HonuaWmsClient(http).GetMapAsync(
                "parcels", new WmsGetMapRequest { Layers = ["parcels"], BoundingBox = "1,2,3,4", Crs = crs })),
        "Feature stream box CRS" => CrsSpellings.RequireLongitudeFirstAsync(Task.FromResult(FeatureStreamWireTranslator.ToSubscribeControlFrame(
            new FeatureStreamSubscribeRequest { SubscriptionId = "s", Source = new FeatureSource { CollectionId = "parcels" }, Bbox = BoxIn(crs) },
            resumeCursorOverride: null).BboxCrs)),
        _ => throw new InvalidOperationException($"No request is defined for {method}."),
    };

    private static FeatureBoundingBox BoxIn(string crs) => new FeatureBoundingBox { MinX = 1, MinY = 2, MaxX = 3, MaxY = 4, Crs = crs };

    private static Task QueryAsync(HttpClient http, FeatureQueryRequest request)
        => ((IHonuaFeatureQueryClient)new HonuaOgcFeaturesClient(http)).QueryAsync(request);
}
