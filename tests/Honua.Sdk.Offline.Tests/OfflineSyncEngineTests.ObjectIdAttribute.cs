// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    [Theory]
    [InlineData("OBJECTID")]
    [InlineData("objectid")]
    [InlineData("FID")]
    public async Task PushAsync_HeldUpdateNamedByItsObjectIdAttribute_HoldsLaterEdits(string field)
    {
        var journal = new ClaimingChangeJournal([UpdateNameByAttribute("op-a", field, 42), UpdateName("op-b", 42, "second")]);
        var server = new RecordingFeatureServer();
        server.FailOnce("op-a", new HttpRequestException("connection dropped"));

        await PushAsync(server, journal);

        Assert.Empty(server.Names);
        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-b"));
    }

    [Fact]
    public async Task PushAsync_UpdateNamedByItsObjectIdAttribute_WaitsForAnEarlierEdit()
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first"), UpdateNameByAttribute("op-b", "OBJECTID", 42)]);
        var server = new RecordingFeatureServer();
        server.FailOnce("op-a", new HttpRequestException("connection dropped"));

        await PushAsync(server, journal);

        Assert.Empty(server.Names);
        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-b"));
    }

    [Fact]
    public async Task PushAsync_UpdateNamedByTheAttributeOfALocalAdd_UsesTheServerAssignedId()
    {
        var client = new FakeEditClient();
        client.Responses.Enqueue(new FeatureEditResponse { AddResults = [new FeatureEditResult { Succeeded = true, ObjectId = 42 }] });
        client.Responses.Enqueue(new FeatureEditResponse { UpdateResults = [new FeatureEditResult { Succeeded = true, ObjectId = 42 }] });
        var add = CreateOperation(OfflineEditOperationKind.Add) with { OperationId = "op-add", Feature = new FeatureEditFeature { ObjectId = -1 } };

        await PushAsync(client, new FakeChangeJournal([add, UpdateNameByAttribute("op-update", "OBJECTID", -1)]));

        Assert.Equal(42, Assert.Single(client.Requests[1].Updates).ObjectId);
    }

    [Fact]
    public async Task PushAsync_UpdateThatNamesNoFeature_IsRefused()
    {
        var journal = new ClaimingChangeJournal([UpdateNameByAttribute("op-a", "parcel_no", 42)]);
        var server = new RecordingFeatureServer();

        var result = await PushAsync(server, journal);

        Assert.Empty(server.Names);
        Assert.Equal(ClaimingChangeJournal.Status.Failed, journal.StatusOf("op-a"));
        Assert.Contains("ObjectId", Assert.Single(result.Failures).Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("OBJECTID", null)]
    [InlineData("parcel_no", "parcel_no")]
    public async Task PullAsync_UnsentUpdateNamedByItsObjectIdAttribute_KeepsTheLocalValue(string field, string? pageField)
    {
        var local = new LocalNameStore([]);
        local.Names["2"] = "local 2";

        await PullNamesAsync(local, [UpdateNameByAttribute("op-a", field, 2)], ServerPage([1, 2]) with { ObjectIdFieldName = pageField });

        Assert.Equal("local 2", local.Names["2"]);
        Assert.Equal("server 1", local.Names["1"]);
    }

    private static OfflineChangeJournalEntry UpdateNameByAttribute(string operationId, string field, long objectId)
    {
        var update = UpdateName(operationId, objectId, "by attribute");
        var attributes = new Dictionary<string, JsonElement>(update.Feature!.Attributes) { [field] = JsonSerializer.SerializeToElement(objectId) };
        return update with { Feature = new FeatureEditFeature { Attributes = attributes } };
    }
}
