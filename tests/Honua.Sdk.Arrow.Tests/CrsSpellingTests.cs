// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.Testing;
using Xunit;

namespace Honua.Sdk.Arrow.Tests;

public sealed class CrsSpellingTests
{
    private static readonly Dictionary<string, CrsMisread[]> Misreads = new()
    {
        ["Arrow items CRS"] = CrsSpellings.UnknownNamesSentAsText,
        ["Arrow items box CRS"] = CrsSpellings.UnknownNamesSentAsText,
    };

    public static TheoryData<string, string> MethodsAndSpellings() => CrsSpellings.ForEach(
        "Arrow items CRS",
        "Arrow items box CRS");

    [Theory]
    [MemberData(nameof(MethodsAndSpellings))]
    public Task EverySpelling_MeansTheSameCrsOrIsRefused(string method, string spelling)
        => CrsSpellings.AssertResolvesAsync(
            spelling, Misreads.GetValueOrDefault(method, []), crs => SendAsync(method, crs));

    private static Task<string?> SendAsync(string method, string crs) => method switch
    {
        "Arrow items CRS" => CrsSpellings.SentParameterAsync("crs", http => ReadItemsAsync(http, new OgcItemsParams { Crs = crs })),
        "Arrow items box CRS" => CrsSpellings.SentParameterAsync("bbox-crs", http => ReadItemsAsync(http, new OgcItemsParams { BboxCrs = crs })),
        _ => throw new InvalidOperationException($"No request is defined for {method}."),
    };

    private static async Task ReadItemsAsync(HttpClient http, OgcItemsParams query)
    {
        await foreach (var batch in new HonuaOgcFeaturesClient(http).GetItemsArrowBatchesAsync("parcels", query))
        {
            batch.Dispose();
        }
    }
}
