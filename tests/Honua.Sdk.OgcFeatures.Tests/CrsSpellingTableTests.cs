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

public sealed class CrsSpellingTableTests
{
    private static readonly Dictionary<string, CrsWireForm> Requests = new()
    {
        ["OGC API Features query output CRS"] = CrsWireForm.LongitudeFirstUri,
        ["OGC API Features query box CRS"] = CrsWireForm.LongitudeFirstUri,
        ["OGC API Features items CRS"] = CrsWireForm.AxisOrderPreservingUri,
        ["OGC API Features items box CRS"] = CrsWireForm.AxisOrderPreservingUri,
        ["OGC API Features items filter CRS"] = CrsWireForm.AxisOrderPreservingUri,
        ["OGC API Maps CRS"] = CrsWireForm.AxisOrderPreservingUri,
        ["OGC API Maps box CRS"] = CrsWireForm.AxisOrderPreservingUri,
        ["WMS map CRS"] = CrsWireForm.WmsCode,
        ["Feature stream box CRS"] = CrsWireForm.ShortCode,
    };

    public static TheoryData<string, string> RequestsAndSpellings() => CrsSpellingTable.ForEach(Requests.Keys);

    [Theory]
    [MemberData(nameof(RequestsAndSpellings))]
    public Task EverySpelling_IsSentAsTheSameCrsOrRefused(string request, string spelling)
        => CrsSpellingTable.AssertSentAsync(spelling, Requests[request], crs => SendAsync(request, crs));

    [Theory]
    [InlineData("OGC API Features query output CRS")]
    [InlineData("OGC API Features items CRS")]
    [InlineData("WMS map CRS")]
    public Task CompoundCrs_IsRefusedInsteadOfLosingItsHeightSystem(string request)
        => Assert.ThrowsAsync<NotSupportedException>(() => SendAsync(request, "EPSG:4326+5773"));

    [Theory]
    [InlineData("OGC API Features query output CRS")]
    [InlineData("OGC API Features query box CRS")]
    [InlineData("OGC API Features items box CRS")]
    public Task NorthingFirstCrs_IsRefusedWhereTheCoordinatesPutEastingFirst(string request)
        => Assert.ThrowsAsync<NotSupportedException>(() => SendAsync(request, "EPSG:3006"));

    [Fact]
    public async Task NorthingFirstCrs_IsSentWhenItsNameDeclaresTheOrder()
        => Assert.Equal(
            "http://www.opengis.net/def/crs/EPSG/0/3006",
            await SendAsync("OGC API Features items box CRS", "urn:ogc:def:crs:EPSG::3006"));

    [Theory]
    [InlineData("CRS:83", "CRS:83")]
    [InlineData("urn:ogc:def:crs:OGC:1.3:CRS27", "CRS:27")]
    public async Task WmsMap_KeepsTheOtherLongitudeFirstNames(string crs, string expected)
        => Assert.Equal(expected, await SendAsync("WMS map CRS", crs));

    [Fact]
    public Task WmsMap_RefusesALongitudeFirstNameWithoutAWmsCode()
        => Assert.ThrowsAsync<NotSupportedException>(() => SendAsync("WMS map CRS", "CRS84h"));

    private static Task<string?> SendAsync(string request, string crs) => request switch
    {
        "OGC API Features query output CRS" => CrsSpellingTable.SentParameterAsync(
            "crs", http => QueryAsync(http, new FeatureQueryRequest { Source = new FeatureSource { CollectionId = "parcels" }, OutputCrs = crs })),
        "OGC API Features query box CRS" => CrsSpellingTable.SentParameterAsync(
            "bbox-crs", http => QueryAsync(http, new FeatureQueryRequest { Source = new FeatureSource { CollectionId = "parcels" }, Bbox = BoxIn(crs) })),
        "OGC API Features items CRS" => CrsSpellingTable.SentParameterAsync(
            "crs", http => new HonuaOgcFeaturesClient(http).GetItemsAsync("parcels", new OgcItemsParams { Crs = crs })),
        "OGC API Features items box CRS" => CrsSpellingTable.SentParameterAsync(
            "bbox-crs", http => new HonuaOgcFeaturesClient(http).GetItemsAsync("parcels", new OgcItemsParams { BboxCrs = crs })),
        "OGC API Features items filter CRS" => CrsSpellingTable.SentParameterAsync(
            "filter-crs", http => new HonuaOgcFeaturesClient(http).GetItemsAsync("parcels", new OgcItemsParams { FilterCrs = crs })),
        "OGC API Maps CRS" => CrsSpellingTable.SentParameterAsync(
            "crs", http => new HonuaOgcMapsClient(http).GetMapAsync(new OgcMapRequest { Crs = crs })),
        "OGC API Maps box CRS" => CrsSpellingTable.SentParameterAsync(
            "bbox-crs", http => new HonuaOgcMapsClient(http).GetMapAsync(new OgcMapRequest { BboxCrs = crs })),
        "WMS map CRS" => CrsSpellingTable.SentParameterAsync(
            "CRS", http => new HonuaWmsClient(http).GetMapAsync(
                "parcels", new WmsGetMapRequest { Layers = ["parcels"], BoundingBox = "1,2,3,4", Crs = crs })),
        "Feature stream box CRS" => Task.FromResult(FeatureStreamWireTranslator.ToSubscribeControlFrame(
            new FeatureStreamSubscribeRequest { SubscriptionId = "s", Source = new FeatureSource { CollectionId = "parcels" }, Bbox = BoxIn(crs) },
            resumeCursorOverride: null).BboxCrs),
        _ => throw new InvalidOperationException($"No request is defined for {request}."),
    };

    private static FeatureBoundingBox BoxIn(string crs) => new FeatureBoundingBox { MinX = 1, MinY = 2, MaxX = 3, MaxY = 4, Crs = crs };

    private static Task QueryAsync(HttpClient http, FeatureQueryRequest request)
        => ((IHonuaFeatureQueryClient)new HonuaOgcFeaturesClient(http)).QueryAsync(request);
}
