// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.Testing;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    [Theory]
    [InlineData(50)]
    [InlineData(1)]
    public async Task SyncAsync_OneOfManyEditsIsHeld_SendsTheOthersAndKeepsTheLocalValue(int batchSize)
    {
        const int heldId = 70;
        var edits = Enumerable.Range(1, 120).Select(id => UpdateName($"op-{id}", id, $"local {id}")).ToArray();
        var journal = new ClaimingChangeJournal(edits);
        var server = new RecordingFeatureServer();
        server.FailOnce($"op-{heldId}", new HttpRequestException("connection dropped"));
        var local = new LocalNameStore(edits);
        var states = new FakeOfflineStore();
        var query = new FakeQueryClient();
        query.Pages.Enqueue(ServerPage(Enumerable.Range(1, 121)));
        var engine = CreateEngine(
            query, server, local, journal,
            options: new OfflineSyncEngineOptions { BatchSize = batchSize }, stateStore: states);

        var result = await engine.SyncAsync(CreateManifest());

        Assert.Equal(119, result.Push.Succeeded);
        Assert.Equal(119, server.Names.Count);
        Assert.Equal(1, result.Push.PendingChangeCount);
        Assert.False(result.Succeeded);
        Assert.Equal($"local {heldId}", local.Names[$"{heldId}"]);
        Assert.Equal("server 71", local.Names["71"]);
        Assert.Equal("server 121", local.Names["121"]);
        Assert.Equal(120, result.Pull.StoredFeatureCount);
        Assert.Equal(OfflineSyncPhase.Failed, states.States[^1].Phase);
        Assert.Equal(1, states.States[^1].PendingChangeCount);
    }

    [Fact]
    public void ToQueryRequest_PageSizeBelowTheMaximum_LimitsTheTotalToTheMaximum()
    {
        var source = CreateManifest().Sources[0];

        Assert.Equal((100, 150), (source.PageSize, source.MaxFeatureCount));
        Assert.Equal(150, source.ToQueryRequest().Limit);
    }

    [Fact]
    public async Task PullAsync_LimitCapsTheWholeStream_StoresEveryFeature()
    {
        const int layerFeatureCount = 250;
        var manifest = CreateManifest();
        manifest = manifest with { Sources = [manifest.Sources[0] with { MaxFeatureCount = null }] };
        var store = new FakeOfflineStore();
        var engine = CreateEngine(
            new TotalLimitQueryClient(layerFeatureCount), new FakeEditClient(), store, new FakeChangeJournal());

        var result = await engine.PullAsync(manifest);

        Assert.Empty(result.Failures);
        Assert.Equal(layerFeatureCount, result.StoredFeatureCount);
    }

    [Fact]
    public async Task PushAsync_JournalKeepsReturningHeldEdits_StillReachesTheEditsBehindThem()
    {
        var edits = Enumerable.Range(1, 10).Select(id => UpdateName($"op-{id}", id, $"local {id}")).ToArray();
        var journal = new FakeChangeJournal(edits);
        var server = new RecordingFeatureServer();
        foreach (var id in Enumerable.Range(1, 5))
        {
            server.FailOnce($"op-{id}", new HttpRequestException("connection dropped"));
        }

        var result = await PushAsync(server, journal, batchSize: 2);

        Assert.Equal(5, result.RetryableFailures);
        Assert.Equal(5, result.Succeeded);
        Assert.Equal(10, result.Loaded);
        Assert.Equal(5, result.PendingChangeCount);
    }

    [Fact]
    public async Task PushAsync_ServerIsUnavailable_StopsWithoutUsingUpTheAttemptsOfEveryEdit()
    {
        var journal = new ClaimingChangeJournal(
            Enumerable.Range(1, 120).Select(id => UpdateName($"op-{id}", id, $"local {id}")));
        var client = new CountingClient(() => throw new TaskCanceledException("The request timed out."));

        var result = await PushAsync(client, journal, batchSize: 40);

        Assert.Equal(50, client.Attempts);
        Assert.Equal(50, result.RetryableFailures);
        Assert.Equal(120, result.PendingChangeCount);
        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-51"));
        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-120"));
    }

    [Fact]
    public async Task SyncAsync_UnresolvedConflictFromAnEarlierRun_KeepsTheLocalValueAndIsReported()
    {
        var edit = UpdateName("op-a", 42, "local 42");
        var journal = new ClaimingChangeJournal([edit]);
        var server = new RecordingFeatureServer();
        server.Reject("op-a", new FeatureEditError { Code = 409, Message = "version changed" });
        await PushAsync(server, journal);
        var local = new LocalNameStore([edit]);
        var query = new FakeQueryClient();
        query.Pages.Enqueue(ServerPage([42]));
        var engine = CreateEngine(query, server, local, journal);

        var result = await engine.SyncAsync(CreateManifest());

        Assert.Equal("local 42", local.Names["42"]);
        Assert.Equal(1, result.Push.PendingChangeCount);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task PullAsync_WithheldRows_CountTowardTheFeatureLimit()
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 1, "local 1")]);
        var local = new LocalNameStore([]);
        var query = new FakeQueryClient();
        query.Pages.Enqueue(ServerPage([1, 2, 3]));
        var manifest = CreateManifest();
        manifest = manifest with { Sources = [manifest.Sources[0] with { MaxFeatureCount = 2 }] };
        var engine = CreateEngine(query, new FakeEditClient(), local, journal);

        var result = await engine.PullAsync(manifest);

        Assert.Equal(1, result.StoredFeatureCount);
        Assert.Equal("server 2", Assert.Single(local.Names).Value);
    }

    [Fact]
    public async Task PullAsync_RowIdentifiedByItsObjectIdField_IsRecognizedAsUnsent()
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "local 42")]);
        var local = new LocalNameStore([]);
        var query = new FakeQueryClient();
        var row = CreateFeature("global-id") with
        {
            Attributes = new Dictionary<string, JsonElement>
            {
                ["OBJECTID"] = JsonSerializer.SerializeToElement(42),
                ["name"] = JsonSerializer.SerializeToElement("server 42"),
            },
        };
        query.Pages.Enqueue(new FeatureQueryResult { Features = [row], NumberReturned = 1, ObjectIdFieldName = "OBJECTID" });
        var engine = CreateEngine(query, new FakeEditClient(), local, journal);

        await engine.PullAsync(CreateManifest());

        Assert.Empty(local.Names);
    }

    [Fact]
    public async Task SyncAsync_RecordsTheRunStartAndKeepsTheLastSuccess()
    {
        var store = new FakeOfflineStore();
        var query = new FakeQueryClient();
        query.Pages.Enqueue(ServerPage([1]));
        var engine = CreateEngine(query, new FakeEditClient(), store, new FakeChangeJournal(), stateStore: store);

        await engine.SyncAsync(CreateManifest());
        var firstRun = store.States.Where(state => state.SourceId is null).ToArray();
        var firstSuccess = firstRun[^1].LastSucceededAtUtc;
        store.States.RemoveRange(0, store.States.Count - 1);

        query.PagesError = new HttpRequestException("connection dropped");
        await engine.SyncAsync(CreateManifest());
        var secondRun = store.States.Skip(1).Where(state => state.SourceId is null).ToArray();

        Assert.Single(firstRun.Select(state => state.LastStartedAtUtc).Distinct());
        Assert.True(firstSuccess >= firstRun[0].LastStartedAtUtc);
        var secondStart = Assert.Single(secondRun.Select(state => state.LastStartedAtUtc).Distinct());
        Assert.True(secondStart >= firstSuccess);
        Assert.Equal(OfflineSyncPhase.Failed, secondRun[^1].Phase);
        Assert.All(secondRun, state => Assert.Equal(firstSuccess, state.LastSucceededAtUtc));
    }

    private static FeatureQueryResult ServerPage(IEnumerable<int> ids)
    {
        var features = ids.Select(id => CreateFeature($"{id}") with
        {
            Attributes = new Dictionary<string, JsonElement> { ["name"] = JsonSerializer.SerializeToElement($"server {id}") },
        }).ToArray();
        return new FeatureQueryResult { Features = features, NumberReturned = features.Length };
    }

    private sealed class TotalLimitQueryClient(int featureCount) : IHonuaFeatureQueryClient
    {
        private const int StreamPageSize = 50;

        public string ProviderName => FeatureProtocolIds.OgcFeatures;

        public Task<FeatureQueryResult> QueryAsync(FeatureQueryRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
            FeatureQueryRequest request,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            var total = Math.Min(request.Limit ?? featureCount, featureCount);
            foreach (var ids in Enumerable.Range(1, total).Chunk(StreamPageSize))
            {
                await Task.Yield();
                yield return new FeatureQueryResult
                {
                    ProviderName = ProviderName,
                    Features = [.. ids.Select(id => CreateFeature(id.ToString()))],
                    NumberReturned = ids.Length,
                };
            }
        }
    }

    private sealed class LocalNameStore(IEnumerable<OfflineChangeJournalEntry> edits) : IOfflineFeatureStore
    {
        private readonly Dictionary<string, string> _refreshIds = [];

        public Dictionary<string, string> Names { get; } = edits.ToDictionary(
            edit => edit.Feature!.Id ?? $"{edit.Feature.ObjectId}", edit => edit.Feature!.Attributes["name"].GetString()!);

        public Action? OnList { get; set; }

        public Task SaveFeaturesAsync(OfflineFeaturePage page, CancellationToken cancellationToken = default)
        {
            foreach (var feature in page.Result.Features)
            {
                Names[feature.Id!] = feature.Attributes["name"].GetString()!;
                _refreshIds[feature.Id!] = page.RefreshId;
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<OfflineFeatureKey>> ListFeaturesOutsideRefreshAsync(
            string packageId, string sourceId, string refreshId, CancellationToken cancellationToken = default)
        {
            var stale = Names.Keys.Where(id => _refreshIds.GetValueOrDefault(id) != refreshId)
                .Select(id => new OfflineFeatureKey { Id = id }).ToArray();
            OnList?.Invoke();
            return Task.FromResult<IReadOnlyList<OfflineFeatureKey>>(stale);
        }

        public Task DeleteFeaturesAsync(
            string packageId, string sourceId, IReadOnlyList<string> featureIds, IReadOnlyList<long> objectIds,
            CancellationToken cancellationToken = default)
        {
            foreach (var id in featureIds.Concat(objectIds.Select(id => $"{id}")))
            {
                Names.Remove(id);
            }

            return Task.CompletedTask;
        }
    }
}
