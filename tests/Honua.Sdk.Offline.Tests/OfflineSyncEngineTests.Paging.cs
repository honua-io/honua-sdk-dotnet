// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    public static TheoryData<string, FeatureQueryResult[]> IncompletePulls => new()
    {
        { "more features than the 2", [ServerPage([1, 2]) with { HasMoreResults = true }] },
        { "more features than the 2", [ServerPage([1, 2]) with { NumberMatched = 3 }] },
        { "more features than the 3", [ServerPage([1, 2]) with { NumberMatched = 4 }, ServerPage([2, 3]) with { NumberMatched = 4 }] },
        { "removed from the source", [ServerPage([1, 2]) with { NumberMatched = 4 }, ServerPage([4]) with { NumberMatched = 3 }] },
        { "already returned", [ServerPage([1, 2]) with { HasMoreResults = true }, ServerPage([1, 2])] },
        { "no page", [] },
    };

    [Theory]
    [MemberData(nameof(IncompletePulls))]
    public async Task PullAsync_IncompleteResult_FailsTheSourceAsRetryable(string reason, FeatureQueryResult[] pages)
    {
        var store = new FakeOfflineStore();

        var result = await PullPagesAsync(store, CreateManifest(), pages);

        var failure = Assert.Single(result.Failures);
        Assert.True(failure.Retryable);
        Assert.Contains(reason, failure.Reason, StringComparison.Ordinal);
        Assert.Empty(store.Checkpoints);
    }

    [Fact]
    public async Task PullAsync_CompleteResult_CountsTheStoredFeatures()
    {
        var store = new FakeOfflineStore();

        var result = await PullPagesAsync(
            store,
            CreateManifest(),
            [
                ServerPage([1, 2]) with { NumberMatched = 3, NumberReturned = 99, HasMoreResults = true },
                ServerPage([3]) with { NumberMatched = 3, NumberReturned = 0 },
            ]);

        Assert.Empty(result.Failures);
        Assert.Equal(3, result.StoredFeatureCount);
        Assert.Equal(3, Assert.Single(store.Checkpoints.Values).PulledFeatureCount);
    }

    [Fact]
    public async Task PullAsync_IdsThatDifferOnlyByLeadingZeros_AreSeparateFeatures()
    {
        var page = ServerPage([42]);

        var result = await PullPagesAsync(
            new FakeOfflineStore(), CreateManifest(),
            [page with { Features = [.. page.Features, CreateFeature("0042")], NumberMatched = 2 }]);

        Assert.Empty(result.Failures);
        Assert.Equal(2, result.StoredFeatureCount);
    }

    [Fact]
    public async Task PullAsync_FeaturesWithBlankIds_AreSeparateFeatures()
    {
        var result = await PullPagesAsync(
            new FakeOfflineStore(), CreateManifest(),
            [ServerPage([1]) with { Features = [CreateFeature(""), CreateFeature("")], NumberMatched = 2 }]);

        Assert.Empty(result.Failures);
    }

    [Fact]
    public async Task PullAsync_RepeatedFeatureUsesUpTheLimit_FailsTheSource()
    {
        var result = await PullPagesAsync(
            new FakeOfflineStore(), WithMaxFeatureCount(3), [ServerPage([1, 2, 2]) with { NumberMatched = 9 }]);

        Assert.True(Assert.Single(result.Failures).Retryable);
    }

    [Fact]
    public async Task PullAsync_MaxFeatureCountReached_IsComplete()
    {
        var manifest = WithMaxFeatureCount(3);
        var store = new FakeOfflineStore();

        var result = await PullPagesAsync(
            store,
            manifest,
            [ServerPage([1, 2]) with { NumberMatched = 9, HasMoreResults = true }, ServerPage([3, 4]) with { NumberMatched = 9, HasMoreResults = true }]);

        Assert.Empty(result.Failures);
        Assert.Equal(3, result.StoredFeatureCount);
    }

    [Fact]
    public async Task PullAsync_MaxFeatureCountOfZero_FailsTheSource()
    {
        var result = await PullPagesAsync(new FakeOfflineStore(), WithMaxFeatureCount(0), [ServerPage([1])]);

        Assert.False(Assert.Single(result.Failures).Retryable);
    }

    private static OfflinePackageManifest WithMaxFeatureCount(int count)
    {
        var manifest = CreateManifest();
        return manifest with { Sources = [manifest.Sources[0] with { MaxFeatureCount = count }] };
    }

    private static Task<OfflinePullResult> PullPagesAsync(
        FakeOfflineStore store, OfflinePackageManifest manifest, IEnumerable<FeatureQueryResult> pages)
    {
        var query = new FakeQueryClient();
        foreach (var page in pages)
        {
            query.Pages.Enqueue(page);
        }

        return CreateEngine(query, new FakeEditClient(), store, new FakeChangeJournal()).PullAsync(manifest);
    }
}
