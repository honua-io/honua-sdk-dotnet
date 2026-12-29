// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.WfsTests.Fixtures;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class EmptyIdSelectionTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task SharedQuery_EmptyIdList_ReturnsNoRowsWithoutARequest(bool hasIds, bool hasFeatureIds)
    {
        using var handler = new MockHttpHandler(request => throw new InvalidOperationException($"Sent {request.RequestUri}"));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaWfsClient(http);
        var request = new FeatureQueryRequest
        {
            Source = new FeatureSource { TypeName = "ns:parks" },
            Ids = hasIds ? [] : null,
            FeatureIds = hasFeatureIds ? [] : null,
        };

        var result = await client.QueryAsync(request);
        Assert.Empty(result.Features);
        Assert.Equal(0, result.NumberMatched);
        await foreach (var page in client.QueryPagesAsync(request))
        {
            Assert.Empty(page.Features);
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.QueryAsync(request, new CancellationToken(canceled: true)));
    }

    [Fact]
    public async Task IdWithAComma_IsRefusedBecauseItWouldSelectTwoFeatures()
    {
        var client = TestHelpers.CreateClient(_ => throw new InvalidOperationException("A request was sent."));

        await Assert.ThrowsAsync<ArgumentException>(() => client.QueryAsync(
            new FeatureQueryRequest { Source = new FeatureSource { TypeName = "honua:parcels" }, FeatureIds = ["parcels.7,8"] }));
    }

    [Fact]
    public async Task QueryThatNamesAVersion_IsRefused()
    {
        var client = TestHelpers.CreateClient(_ => throw new InvalidOperationException("A request was sent."));

        await Assert.ThrowsAsync<NotSupportedException>(() => client.QueryAsync(
            new FeatureQueryRequest { Source = new FeatureSource { TypeName = "honua:parcels" }, VersionName = "sprint" }));
    }
}
