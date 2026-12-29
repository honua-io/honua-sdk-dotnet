// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;
using Polly.CircuitBreaker;
using Polly.Timeout;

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

    public static TheoryData<Exception, bool> PagingErrors() => new()
    {
        { new IOException("The connection was reset."), true },
        { new TimeoutRejectedException("The request took too long."), true },
        { new BrokenCircuitException("Requests are paused."), true },
        { new InvalidOperationException("Paging stopped.", new TaskCanceledException("timed out", new TimeoutException())), true },
        { new InvalidOperationException("Paging stopped.", new HttpRequestException("reset", new IOException("reset"))), true },
        { new HonuaHttpException("denied", new HttpRequestException("reset", new IOException("reset"))), true },
        { new InvalidOperationException("Paging stopped.", new FormatException("bad offset")), false },
        { new InvalidOperationException("The client is not configured."), false },
        { new ArgumentException("The page size is not valid."), false },
        { new HonuaHttpException("denied", new HonuaHttpFailure { StatusCode = HttpStatusCode.Forbidden, InnerException = new IOException("reset") }), false },
    };

    [Theory]
    [MemberData(nameof(PagingErrors), DisableDiscoveryEnumeration = true)]
    public async Task PullAsync_PagingError_IsRetryableWhenItsCauseIsTransient(Exception error, bool retryable)
    {
        var query = new FakeQueryClient { PagesError = error };
        query.Pages.Enqueue(ServerPage([1]) with { HasMoreResults = true });

        var result = await CreateEngine(query, new FakeEditClient(), new FakeOfflineStore(), new FakeChangeJournal()).PullAsync(CreateManifest());

        Assert.Equal(retryable, Assert.Single(result.Failures).Retryable);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(1000)]
    [InlineData(3)]
    public async Task PullAsync_SourceRepeatsAPageAndProvesNothing_StopsAtTheFirstRepeat(int? maxFeatureCount)
    {
        var store = new FakeOfflineStore();
        var repeated = PageWithoutIds("""{"type":"Point","coordinates":[1,2]}""", "open", "closed");

        var result = await PullPagesAsync(store, WithMaxFeatureCount(maxFeatureCount), Enumerable.Repeat(repeated, 1000));

        Assert.Contains("returned the same page twice", Assert.Single(result.Failures).Reason, StringComparison.Ordinal);
        Assert.Single(store.Pages);
        Assert.Empty(store.Checkpoints);
    }

    public static TheoryData<FeatureQueryResult[]> DistinctPagesWithoutIds()
    {
        const string point = """{"type":"Point","coordinates":[1,2]}""";
        var first = PageWithoutIds(point, "open", "open");
        return
        [
            [first, PageWithoutIds(point, "open", "closed") with { HasMoreResults = false }],
            [first, PageWithoutIds("""{"type":"Point","coordinates":[1,3]}""", "open", "open"), first with { HasMoreResults = false }],
            [first, PageWithoutIds(point, "open"), first with { HasMoreResults = false }],
            [first, first with { HasMoreResults = false }],
            [first with { NumberMatched = 6 }, first with { NumberMatched = 6 }, first with { NumberMatched = 6, HasMoreResults = false }],
        ];
    }

    [Theory]
    [MemberData(nameof(DistinctPagesWithoutIds), DisableDiscoveryEnumeration = true)]
    public async Task PullAsync_PagesWithoutIdsThatDifferOrEnd_AreAllStored(FeatureQueryResult[] pages)
    {
        var store = new FakeOfflineStore();

        var result = await PullPagesAsync(store, WithMaxFeatureCount(null), pages);

        Assert.Empty(result.Failures);
        Assert.Equal(pages.Length, store.Pages.Count);
    }

    private static FeatureQueryResult PageWithoutIds(string geometry, params string[] statuses) => new()
    {
        HasMoreResults = true,
        Features = statuses.Select(status => new FeatureRecord
        {
            Attributes = new Dictionary<string, JsonElement> { ["status"] = JsonSerializer.SerializeToElement(status) },
            Geometry = JsonElement.Parse(geometry),
        }).ToArray(),
    };

    private static OfflinePackageManifest WithMaxFeatureCount(int? count)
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
