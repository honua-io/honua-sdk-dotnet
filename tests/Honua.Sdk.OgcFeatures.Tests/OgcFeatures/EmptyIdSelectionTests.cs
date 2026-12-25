// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Models;

namespace Honua.Sdk.OgcFeatures.Tests.OgcFeatures;

public sealed class EmptyIdSelectionTests
{
    private static readonly OgcItemsParams NoIds = new() { Ids = [] };

    [Fact]
    public Task NativeItems_EmptyIdListAndCanceledToken_Throws()
        => WithoutRequestAsync(async client =>
        {
            var canceled = new CancellationToken(canceled: true);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.GetItemsAsync("parks", NoIds, canceled));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => client.GetItemsPagesAsync("parks", NoIds, canceled).CountAsync().AsTask());
        });

    [Fact]
    public Task IdWithAComma_IsRefusedBecauseItWouldSelectTwoFeatures()
        => WithoutRequestAsync(async client =>
        {
            await Assert.ThrowsAsync<ArgumentException>(() => client.GetItemsAsync("parks", new OgcItemsParams { Ids = ["7,8"] }));
            await Assert.ThrowsAsync<ArgumentException>(() => client.QueryAsync(new FeatureQueryRequest
            {
                Source = new FeatureSource { CollectionId = "parks" },
                FeatureIds = ["7,8"],
            }));
        });

    [Fact]
    public Task QueryThatNamesAVersion_IsRefused()
        => WithoutRequestAsync(client => Assert.ThrowsAsync<NotSupportedException>(() => client.QueryAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { CollectionId = "parks" },
            VersionName = "sprint",
        })));

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public Task SharedQuery_EmptyIdList_ReturnsNoRowsWithoutARequest(bool hasIds, bool hasFeatureIds)
        => WithoutRequestAsync(async client =>
        {
            var request = new FeatureQueryRequest
            {
                Source = new FeatureSource { CollectionId = "parks" },
                Ids = hasIds ? [] : null,
                FeatureIds = hasFeatureIds ? [] : null,
            };

            var result = await client.QueryAsync(request);
            Assert.Empty(result.Features);
            Assert.Equal(0, result.NumberMatched);
            Assert.False(result.HasMoreResults);
            await foreach (var page in client.QueryPagesAsync(request))
            {
                Assert.Empty(page.Features);
            }
        });

    [Fact]
    public Task NativeItems_EmptyIdList_ReturnsNoFeaturesWithoutARequest()
        => WithoutRequestAsync(async client =>
        {
            var page = await client.GetItemsAsync("parks", NoIds);
            Assert.Empty(page.Features!);
            Assert.Equal(0, page.NumberMatched);
            await foreach (var streamed in client.GetItemsPagesAsync("parks", NoIds))
            {
                Assert.Empty(streamed.Features!);
            }
        });

    [Fact]
    public Task EncodedItems_EmptyIdList_ThrowsWithoutARequest()
        => WithoutRequestAsync(async client =>
        {
            await Assert.ThrowsAsync<ArgumentException>(() => client.GetItemsRawAsync("parks", NoIds));
            await Assert.ThrowsAsync<ArgumentException>(() => client.GetItemsStreamAsync("parks", NoIds));
            await Assert.ThrowsAsync<ArgumentException>(() => client.GetItemsVectorAsync("parks", NoIds));
        });

    private static async Task WithoutRequestAsync(Func<HonuaOgcFeaturesClient, Task> read)
    {
        using var handler = new MockHttpHandler(request => throw new InvalidOperationException($"Sent {request.RequestUri}"));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        await read(new HonuaOgcFeaturesClient(http));
    }
}
