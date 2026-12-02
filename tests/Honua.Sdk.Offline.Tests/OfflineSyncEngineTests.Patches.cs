// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    [Fact]
    public async Task PushAsync_RetriesIncompletePatchThenPreservesTheDocumentInManualReview()
    {
        var journal = new FakeChangeJournal([CreateOperation(OfflineEditOperationKind.Patch)]);
        var editClient = new FakeEditClient();
        editClient.Responses.Enqueue(new FeatureEditResponse());
        editClient.Responses.Enqueue(new FeatureEditResponse
        {
            PatchResults = [new FeatureEditResult { Error = new FeatureEditError { Code = 409, Message = "stale edit" } }],
        });
        var engine = CreateEngine(new FakeQueryClient(), editClient, new FakeOfflineStore(), journal,
            options: new OfflineSyncEngineOptions { ConflictStrategy = OfflineConflictStrategy.ManualReview });

        Assert.Equal(1, (await engine.PushAsync("field-area-1")).RetryableFailures);
        Assert.Equal(1, (await engine.PushAsync("field-area-1")).Conflicts);
        Assert.Empty(journal.Succeeded);
        var conflict = Assert.Single(journal.Conflicts);
        Assert.Equal(409, conflict.Error?.Code);
        var patch = Assert.Single(editClient.Requests[0].Patches);
        Assert.Equal("park-42", patch.Id);
        Assert.Equal(JsonValueKind.Null, patch.Patch.GetProperty("properties").GetProperty("name").ValueKind);
        Assert.Same(patch, conflict.LocalOperation.Patch);
    }

    [Fact]
    public async Task PushAsync_UnsupportedPatchLeavesLaterOperationsRunnable()
    {
        var patch = CreateOperation(OfflineEditOperationKind.Patch);
        var add = CreateOperation(OfflineEditOperationKind.Add) with { OperationId = "op-2" };
        var journal = new FakeChangeJournal([patch, add]);
        var client = new FakeEditClient { EditCapabilities = new FeatureEditCapabilities { SupportsAdds = true } };
        client.Responses.Enqueue(new FeatureEditResponse { AddResults = [new FeatureEditResult { Succeeded = true }] });
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal);

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.FatalFailures);
        Assert.Equal(1, result.Succeeded);
        Assert.Contains(patch.OperationId, journal.Failed.Keys);
        Assert.Single(Assert.Single(client.Requests).Adds);
    }

    [Fact]
    public async Task PushAsync_PreservesOriginalPatchConflictWhenForceWriteIsUnsupported()
    {
        OfflineChangeJournalEntry entry;
        using (var document = JsonDocument.Parse("""{"properties":{"name":null}}"""))
        {
            entry = CreateOperation(OfflineEditOperationKind.Patch) with
            {
                Patch = new FeatureEditPatch { Id = "42", Patch = document.RootElement },
            };
        }

        var journal = new FakeChangeJournal([entry]);
        var client = new FakeEditClient { RejectForceWrite = true };
        client.Responses.Enqueue(new FeatureEditResponse
        {
            PatchResults = [new FeatureEditResult { Error = new FeatureEditError { Code = 409, Message = "version changed" } }],
        });
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal,
            options: new OfflineSyncEngineOptions { ConflictStrategy = OfflineConflictStrategy.ClientWins });

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.Conflicts);
        Assert.True(client.Requests[1].ForceWrite);
        var conflict = Assert.Single(journal.Conflicts);
        Assert.Equal(409, conflict.Error?.Code);
        Assert.Equal("version changed", conflict.Reason);
        Assert.Equal(JsonValueKind.Null, conflict.LocalOperation.Patch!.Patch.GetProperty("properties").GetProperty("name").ValueKind);
    }
}
