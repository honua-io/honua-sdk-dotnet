// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Honua.Sdk.Testing;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class CrsSpellingTests
{
    private static readonly CrsMisread[] MisreadByFeatureQuery =
    [
        .. CrsSpellings.UnknownNamesSentAsText,
        new("the text 'latitude-first urn:x-ogc:def:crs:EPSG:4326'", "urn:x-ogc:def:crs:EPSG:4326"),
    ];

    private static readonly Dictionary<string, CrsMisread[]> Misreads = new()
    {
        ["WFS query output CRS"] = MisreadByFeatureQuery,
        ["WFS query box CRS"] = MisreadByFeatureQuery,
        ["WFS features CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["WFS features box CRS"] = CrsSpellings.UnknownNamesSentAsText,
    };

    public static TheoryData<string, string> MethodsAndSpellings() => CrsSpellings.ForEach(
        "WFS query output CRS",
        "WFS query box CRS",
        "WFS features CRS",
        "WFS features box CRS");

    [Theory]
    [MemberData(nameof(MethodsAndSpellings))]
    public Task EverySpelling_MeansTheSameCrsOrIsRefused(string method, string spelling)
        => CrsSpellings.AssertResolvesAsync(
            spelling, Misreads.GetValueOrDefault(method, []), crs => SendAsync(method, crs));

    private static Task<string?> SendAsync(string method, string crs) => method switch
    {
        "WFS query output CRS" => CrsSpellings.RequireLongitudeFirstAsync(CrsSpellings.SentParameterAsync(
            "SRSNAME", http => QueryAsync(http, new FeatureQueryRequest { Source = new FeatureSource { TypeName = "parcels" }, OutputCrs = crs }))),
        "WFS query box CRS" => CrsSpellings.RequireLongitudeFirstAsync(SentBoxCrsAsync(
            http => QueryAsync(http, new FeatureQueryRequest { Source = new FeatureSource { TypeName = "parcels" }, Bbox = BoxIn(crs) }))),
        "WFS features CRS" => CrsSpellings.SentParameterAsync(
            "SRSNAME", http => new HonuaWfsClient(http).GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "parcels", SrsName = crs })),
        "WFS features box CRS" => SentBoxCrsAsync(http => new HonuaWfsClient(http).GetFeaturesAsync(new GetFeaturesRequest
            {
                TypeNames = "parcels",
                Bbox = new WfsBoundingBox { MinX = 1, MinY = 2, MaxX = 3, MaxY = 4, Crs = crs },
            })),
        _ => throw new InvalidOperationException($"No request is defined for {method}."),
    };

    private static FeatureBoundingBox BoxIn(string crs) => new FeatureBoundingBox { MinX = 1, MinY = 2, MaxX = 3, MaxY = 4, Crs = crs };

    private static async Task<string?> SentBoxCrsAsync(Func<HttpClient, Task> call)
        => (await CrsSpellings.SentParameterAsync("BBOX", call))?.Split(',').ElementAtOrDefault(4);

    private static Task QueryAsync(HttpClient http, FeatureQueryRequest request)
        => ((IHonuaFeatureQueryClient)new HonuaWfsClient(http)).QueryAsync(request);
}
