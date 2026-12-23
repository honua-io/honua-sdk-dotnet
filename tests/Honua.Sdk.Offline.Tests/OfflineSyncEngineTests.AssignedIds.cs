// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    [Theory]
    [InlineData("local-1", null, "tree-0042", null)]
    [InlineData("local-1", null, null, 42L)]
    [InlineData(null, -1L, "42", 42L)]
    public async Task PushAsync_EditsBehindAnAddInTheSameBatch_UseTheServerAssignedIds(
        string? localId, long? localObjectId, string? serverId, long? serverObjectId)
    {
        var client = new FakeEditClient();
        client.Responses.Enqueue(new FeatureEditResponse
        {
            AddResults = [new FeatureEditResult { Succeeded = true, Id = serverId, ObjectId = serverObjectId }],
        });
        client.Responses.Enqueue(new FeatureEditResponse { UpdateResults = [new FeatureEditResult { Succeeded = true }] });
        client.Responses.Enqueue(new FeatureEditResponse { PatchResults = [new FeatureEditResult { Succeeded = true }] });
        client.Responses.Enqueue(new FeatureEditResponse { DeleteResults = [new FeatureEditResult { Succeeded = true }] });
        var feature = new FeatureEditFeature { Id = localId, ObjectId = localObjectId };
        var patch = new FeatureEditPatch { Id = localId, ObjectId = localObjectId, Patch = JsonSerializer.SerializeToElement(new { }) };

        var result = await PushAsync(client, new FakeChangeJournal([
            CreateOperation(OfflineEditOperationKind.Add) with { OperationId = "op-add", Feature = feature },
            CreateOperation(OfflineEditOperationKind.Update) with { OperationId = "op-update", Feature = feature },
            CreateOperation(OfflineEditOperationKind.Patch) with { OperationId = "op-patch", Patch = patch },
            CreateOperation(OfflineEditOperationKind.Delete) with
            {
                OperationId = "op-delete",
                DeleteIds = localId is null ? [] : [localId],
                DeleteObjectIds = localObjectId is null ? [] : [localObjectId.Value],
            },
        ]));

        Assert.Equal(4, result.Succeeded);
        var update = Assert.Single(client.Requests[1].Updates);
        Assert.Equal((serverId, serverObjectId), (update.Id, update.ObjectId));
        var patched = Assert.Single(client.Requests[2].Patches);
        Assert.Equal((serverId, serverObjectId), (patched.Id, patched.ObjectId));
        var deletedIds = client.Requests[3].DeleteIds.Concat(client.Requests[3].DeleteObjectIds.Select(id => $"{id}"));
        Assert.Equal([serverId ?? $"{serverObjectId}"], deletedIds);
    }

    [Fact]
    public async Task PushAsync_DeleteOfAnAddedAndAnotherFeature_ReplacesOnlyTheLocalId()
    {
        var client = new FakeEditClient();
        client.Responses.Enqueue(new FeatureEditResponse { AddResults = [new FeatureEditResult { Succeeded = true, ObjectId = 42 }] });
        client.Responses.Enqueue(new FeatureEditResponse
        {
            DeleteResults = [new FeatureEditResult { Succeeded = true }, new FeatureEditResult { Succeeded = true }],
        });

        await PushAsync(client, new FakeChangeJournal([
            CreateOperation(OfflineEditOperationKind.Add) with { Feature = new FeatureEditFeature { ObjectId = -1 } },
            CreateOperation(OfflineEditOperationKind.Delete) with { OperationId = "op-2", DeleteObjectIds = [-1, 7] },
        ]));

        Assert.Equal([7, 42], client.Requests[1].DeleteObjectIds.Order());
        Assert.Empty(client.Requests[1].DeleteIds);
    }
}
