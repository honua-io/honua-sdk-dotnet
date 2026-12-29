// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.Testing;
using Xunit;

namespace Honua.Sdk.Arrow.Tests;

public sealed class CrsSpellingTableTests
{
    private static readonly Dictionary<string, CrsWireForm> Requests = new()
    {
        ["Arrow items CRS"] = CrsWireForm.AxisOrderPreservingUri,
        ["Arrow items box CRS"] = CrsWireForm.AxisOrderPreservingUri,
    };

    public static TheoryData<string, string> RequestsAndSpellings() => CrsSpellingTable.ForEach(Requests.Keys);

    [Theory]
    [MemberData(nameof(RequestsAndSpellings))]
    public Task EverySpelling_IsSentAsTheSameCrsOrRefused(string request, string spelling)
        => CrsSpellingTable.AssertSentAsync(spelling, Requests[request], crs => SendAsync(request, crs));

    private static Task<string?> SendAsync(string request, string crs) => request switch
    {
        "Arrow items CRS" => CrsSpellingTable.SentParameterAsync("crs", http => ReadItemsAsync(http, new OgcItemsParams { Crs = crs })),
        "Arrow items box CRS" => CrsSpellingTable.SentParameterAsync("bbox-crs", http => ReadItemsAsync(http, new OgcItemsParams { BboxCrs = crs })),
        _ => throw new InvalidOperationException($"No request is defined for {request}."),
    };

    private static async Task ReadItemsAsync(HttpClient http, OgcItemsParams query)
    {
        await foreach (var batch in new HonuaOgcFeaturesClient(http).GetItemsArrowBatchesAsync("parcels", query))
        {
            batch.Dispose();
        }
    }
}
