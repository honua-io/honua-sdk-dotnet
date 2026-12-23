// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Honua.Sdk.Testing;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class CrsSpellingTableTests
{
    private static readonly Dictionary<string, CrsWireForm> Requests = new()
    {
        ["WFS query output CRS"] = CrsWireForm.LongitudeFirstUri,
        ["WFS query box CRS"] = CrsWireForm.LongitudeFirstUri,
        ["WFS features CRS"] = CrsWireForm.AxisOrderPreservingUri,
        ["WFS features box CRS"] = CrsWireForm.LongitudeFirstUri,
    };

    public static TheoryData<string, string> RequestsAndSpellings() => CrsSpellingTable.ForEach(Requests.Keys);

    [Theory]
    [MemberData(nameof(RequestsAndSpellings))]
    public Task EverySpelling_IsSentAsTheSameCrsOrRefused(string request, string spelling)
        => CrsSpellingTable.AssertSentAsync(spelling, Requests[request], crs => SendAsync(request, crs));

    private static Task<string?> SendAsync(string request, string crs) => request switch
    {
        "WFS query output CRS" => CrsSpellingTable.SentParameterAsync(
            "SRSNAME", http => QueryAsync(http, new FeatureQueryRequest { Source = new FeatureSource { TypeName = "parcels" }, OutputCrs = crs })),
        "WFS query box CRS" => SentBoxCrsAsync(
            http => QueryAsync(http, new FeatureQueryRequest { Source = new FeatureSource { TypeName = "parcels" }, Bbox = BoxIn(crs) })),
        "WFS features CRS" => CrsSpellingTable.SentParameterAsync(
            "SRSNAME", http => new HonuaWfsClient(http).GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "parcels", SrsName = crs })),
        "WFS features box CRS" => SentBoxCrsAsync(http => new HonuaWfsClient(http).GetFeaturesAsync(new GetFeaturesRequest
            {
                TypeNames = "parcels",
                Bbox = new WfsBoundingBox { MinX = 1, MinY = 2, MaxX = 3, MaxY = 4, Crs = crs },
            })),
        _ => throw new InvalidOperationException($"No request is defined for {request}."),
    };

    private static FeatureBoundingBox BoxIn(string crs) => new FeatureBoundingBox { MinX = 1, MinY = 2, MaxX = 3, MaxY = 4, Crs = crs };

    private static async Task<string?> SentBoxCrsAsync(Func<HttpClient, Task> call)
        => (await CrsSpellingTable.SentParameterAsync("BBOX", call))?.Split(',').ElementAtOrDefault(4);

    private static Task QueryAsync(HttpClient http, FeatureQueryRequest request)
        => ((IHonuaFeatureQueryClient)new HonuaWfsClient(http)).QueryAsync(request);
}
