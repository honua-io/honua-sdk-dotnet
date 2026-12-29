// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    [Fact]
    public async Task PullAsync_FeatureDeletedOnTheServer_IsRemovedLocally()
    {
        var local = new LocalNameStore([]);
        await PullNamesAsync(local, [], ServerPage([1, 2, 3]));

        var result = await PullNamesAsync(local, [], ServerPage([1]), ServerPage([3]));

        Assert.Empty(result.Failures);
        Assert.Equal(["1", "3"], local.Names.Keys.Order());
    }

    [Fact]
    public async Task PullAsync_EveryFeatureDeletedOnTheServer_EmptiesTheSource()
    {
        var local = new LocalNameStore([]);
        await PullNamesAsync(local, [], ServerPage([1, 2]));

        await PullNamesAsync(local, [], ServerPage([]));

        Assert.Empty(local.Names);
    }

    [Fact]
    public async Task PullAsync_FeatureLimit_KeepsExactlyThePulledFeatures()
    {
        var local = new LocalNameStore([]);
        await PullNamesAsync(local, [], ServerPage([1, 2, 3]));
        var query = new FakeQueryClient();
        query.Pages.Enqueue(ServerPage([0, 1, 2]) with { NumberMatched = 4, HasMoreResults = true });
        var engine = CreateEngine(query, new FakeEditClient(), local, new ListJournal([]));

        var result = await engine.PullAsync(WithMaxFeatureCount(3));

        Assert.Empty(result.Failures);
        Assert.Equal(["0", "1", "2"], local.Names.Keys.Order());
    }

    [Fact]
    public async Task PullAsync_UnsentEdits_KeepTheirFeatures()
    {
        var local = new LocalNameStore([AddName("op-add", "local-1")]);
        await PullNamesAsync(local, [AddName("op-add", "local-1")], ServerPage([1, 2, 3]));

        await PullNamesAsync(
            local, [AddName("op-add", "local-1"), UpdateName("op-update", 2, "local 2")], ServerPage([1]));

        Assert.Equal(["1", "2", "local-1"], local.Names.Keys.Order());
    }

    [Fact]
    public async Task PullAsync_EditEnqueuedAfterTheLastPage_KeepsItsFeature()
    {
        var local = new LocalNameStore([]);
        await PullNamesAsync(local, [], ServerPage([1, 2]));
        var edits = new List<OfflineChangeJournalEntry>();
        local.OnList = () => edits.Add(UpdateName("op-late", 2, "local 2"));

        await PullNamesAsync(local, edits, ServerPage([1]));

        Assert.Equal(["1", "2"], local.Names.Keys.Order());
    }

    [Fact]
    public async Task PullAsync_UnsentAddWithoutIdentifier_RemovesNothing()
    {
        var local = new LocalNameStore([]);
        await PullNamesAsync(local, [], ServerPage([1, 2]));
        var add = AddName("op-add", "ignored") with { Feature = new FeatureEditFeature() };

        var result = await PullNamesAsync(local, [add], ServerPage([1]));

        Assert.Empty(result.Failures);
        Assert.Equal(["1", "2"], local.Names.Keys.Order());
    }

    [Fact]
    public async Task PullAsync_EditOfAnotherSource_DoesNotKeepTheFeature()
    {
        var local = new LocalNameStore([]);
        await PullNamesAsync(local, [], ServerPage([1, 2]));

        await PullNamesAsync(local, [UpdateName("op-a", 2, "local 2") with { SourceId = "trails" }], ServerPage([1]));

        Assert.Equal(["1"], local.Names.Keys);
    }

    [Fact]
    public async Task PullAsync_FailsAfterTheFirstPage_KeepsEveryStoredFeature()
    {
        var local = new LocalNameStore([]);
        await PullNamesAsync(local, [], ServerPage([1, 2, 3]));

        var result = await PullNamesAsync(local, [], ServerPage([1]) with { HasMoreResults = true });

        Assert.Single(result.Failures);
        Assert.Equal(["1", "2", "3"], local.Names.Keys.Order());
    }

    private static OfflineChangeJournalEntry AddName(string operationId, string id)
    {
        var edit = UpdateName(operationId, 0, $"new {id}");
        return edit with
        {
            OperationKind = OfflineEditOperationKind.Add,
            Feature = edit.Feature! with { Id = id, ObjectId = null },
        };
    }

    private static Task<OfflinePullResult> PullNamesAsync(
        LocalNameStore local, IReadOnlyList<OfflineChangeJournalEntry> unsentEdits, params FeatureQueryResult[] pages)
    {
        var query = new FakeQueryClient();
        foreach (var page in pages)
        {
            query.Pages.Enqueue(page);
        }

        var engine = CreateEngine(query, new FakeEditClient(), local, new ListJournal(unsentEdits));
        return engine.PullAsync(CreateManifest());
    }

    private sealed class ListJournal(IReadOnlyList<OfflineChangeJournalEntry> unsentEdits) : FakeChangeJournal([]), IOfflineChangeJournal
    {
        Task<IReadOnlyList<OfflineChangeJournalEntry>> IOfflineChangeJournal.GetUnsentAsync(
            string packageId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<OfflineChangeJournalEntry>>(unsentEdits.ToArray());
    }
}
