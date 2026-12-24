// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Formats;
using Honua.Sdk.OgcFeatures.Wfs.Models;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class WfsAnswerTests
{
    private const string Rows = """{"type":"FeatureCollection","features":[{"type":"Feature","id":"parks.1","geometry":{"type":"Point","coordinates":[1,2]},"properties":{}}]}""";
    private static readonly GetFeaturesRequest Request = new() { TypeNames = "parks" };

    [Theory]
    [InlineData("""{"type":"FeatureCollection","features":[""")]
    [InlineData("""{"type":"FeatureCollection","features":7}""")]
    public async Task GetFeaturesAsync_MalformedJson_IsAnInvalidResponse(string body)
    {
        Func<HonuaWfsClient, Task>[] reads =
        [
            client => client.GetFeaturesAsync(Request),
            client => client.GetFeaturesAsync(Request, new GeoJsonFeatureCollectionHandler()),
            client => client.QueryAsync(ParksIn(crs: null)),
        ];
        foreach (var read in reads)
        {
            var failure = await WithReplyAsync(body, client => Assert.ThrowsAnyAsync<HonuaException>(() => read(client)));

            Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
        }
    }

    [Fact]
    public async Task QueryAsync_NorthFirstOutputCrsThatTheServerDoesNotName_Throws()
    {
        var failure = await WithReplyAsync(Rows, client => Assert.ThrowsAsync<HonuaHttpException>(() => client.QueryAsync(ParksIn("EPSG:3851"))));

        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
        Assert.Contains("EPSG:3851", failure.Message, StringComparison.Ordinal);
    }

    private static FeatureQueryRequest ParksIn(string? crs) => new() { Source = new FeatureSource { TypeName = "parks" }, OutputCrs = crs };

    private static async Task<T> WithReplyAsync<T>(string body, Func<HonuaWfsClient, Task<T>> read)
    {
        using var handler = new MockHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/geo+json"),
        }));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        return await read(new HonuaWfsClient(http));
    }
}
