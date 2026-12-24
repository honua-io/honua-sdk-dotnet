// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Testing;

namespace Honua.Sdk.OgcFeatures.Tests.OgcFeatures;

public sealed class OgcCollectionPagingTests
{
    [Fact]
    public async Task ListCollections_ReadsEveryPage()
    {
        var client = Client(request => request.RequestUri!.Query.Contains("page=2", StringComparison.Ordinal)
            ? """{"collections":[{"id":"b"}]}"""
            : """{"collections":[{"id":"a"}],"links":[{"rel":"next","href":"/ogc/features/collections?f=json&page=2"}]}""");

        Assert.Equal(["a", "b"], (await client.ListCollectionsAsync()).Select(collection => collection.Id));
    }

    [Fact]
    public async Task VectorItems_ThatAreNotReadable_RaiseTheSharedFailure()
    {
        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => Client(_ => "<html>maintenance</html>").GetItemsVectorAsync("parcels"));

        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
    }

    private static HonuaOgcFeaturesClient Client(Func<HttpRequestMessage, string> answer)
        => new(new HttpClient(new MockHttpHandler(request => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer(request), Encoding.UTF8, "application/json") })))
        {
            BaseAddress = new Uri("https://gis.example.test"),
        });
}
