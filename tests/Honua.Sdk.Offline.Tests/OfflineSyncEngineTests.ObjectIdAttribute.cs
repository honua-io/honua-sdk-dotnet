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

        await PushByAttributeAsync(server, journal, field);

        Assert.Empty(server.Names);
        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-b"));
    }

    [Fact]
    public async Task PushAsync_UpdateNamedByItsObjectIdAttribute_WaitsForAnEarlierEdit()
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first"), UpdateNameByAttribute("op-b", "OBJECTID", 42)]);
        var server = new RecordingFeatureServer();
        server.FailOnce("op-a", new HttpRequestException("connection dropped"));

        await PushByAttributeAsync(server, journal, "OBJECTID");

        Assert.Empty(server.Names);
        Assert.Equal(ClaimingChangeJournal.Status.Pending, journal.StatusOf("op-b"));
    }

    [Theory]
    [InlineData(null, -1L, 42L)]
    [InlineData(-1L, null, 42L)]
    [InlineData(null, 7L, 7L)]
    public async Task PushAsync_UpdateNamedByTheAttributeOfALocalAdd_UsesTheServerAssignedId(long? addId, long? addAttribute, long expected)
    {
        var updated = addAttribute ?? addId!.Value;
        var client = new FakeEditClient();
        client.Responses.Enqueue(new FeatureEditResponse { AddResults = [new FeatureEditResult { Succeeded = true, ObjectId = 42 }] });
        client.Responses.Enqueue(new FeatureEditResponse { UpdateResults = [new FeatureEditResult { Succeeded = true, ObjectId = 42 }] });
        var add = CreateOperation(OfflineEditOperationKind.Add) with { OperationId = "op-add", Feature = AddedFeature(addId, addAttribute) };

        await PushByAttributeAsync(client, new FakeChangeJournal([add, UpdateNameByAttribute("op-update", "OBJECTID", updated)]), "OBJECTID");

        var sent = Assert.Single(client.Requests[1].Updates);
        Assert.Equal(expected, sent.ObjectId);
        Assert.DoesNotContain("OBJECTID", sent.Attributes.Keys);
    }

    [Fact]
    public async Task PushAsync_HeldAddWithALocalIdAttribute_HoldsItsUpdate()
    {
        var client = new FakeEditClient();
        client.Responses.Enqueue(new FeatureEditResponse { Error = new FeatureEditError { Code = 503, Message = "busy" } });
        var add = CreateOperation(OfflineEditOperationKind.Add) with { OperationId = "op-add", Feature = AddedFeature(objectId: null, attribute: -1) };

        await PushByAttributeAsync(client, new ClaimingChangeJournal([add, UpdateNameByAttribute("op-update", "OBJECTID", -1)]), "OBJECTID");

        Assert.Empty(Assert.Single(client.Requests).Updates);
    }

    [Theory]
    [InlineData("""{"parcel_no":42}""")]
    [InlineData("""{"OBJECTID":null}""")]
    [InlineData("""{"OBJECTID":42.5}""")]
    public async Task PushAsync_UpdateThatNamesNoFeature_IsRefused(string ids)
    {
        var journal = new ClaimingChangeJournal([UpdateNameByAttributes("op-a", ids)]);
        var server = new RecordingFeatureServer();

        var result = await PushAsync(server, journal);

        Assert.Empty(server.Names);
        Assert.Equal(ClaimingChangeJournal.Status.Failed, journal.StatusOf("op-a"));
        Assert.Contains("ObjectId", Assert.Single(result.Failures).Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"FID":900,"OBJECTID":42}""", "900")]
    [InlineData("""{"OBJECTID":42,"FID":"A-17"}""", "A-17")]
    [InlineData("""{"OBJECTID":42.0,"FID":null}""", "")]
    public async Task PushAsync_ServerNamesTheObjectIdField_SendsItsValueAndKeepsOtherAttributes(string ids, string fid)
    {
        var client = new FakeEditClient();
        client.Responses.Enqueue(new FeatureEditResponse { UpdateResults = [new FeatureEditResult { Succeeded = true, ObjectId = 42 }] });

        await PushByAttributeAsync(client, new FakeChangeJournal([UpdateNameByAttributes("op-a", ids)]), "OBJECTID");

        var sent = Assert.Single(Assert.Single(client.Requests).Updates);
        Assert.Equal(42, sent.ObjectId);
        Assert.DoesNotContain("OBJECTID", sent.Attributes.Keys);
        Assert.Equal(fid, sent.Attributes["FID"].ToString());
    }

    [Theory]
    [InlineData("""{"OBJECTID":7,"OBJECTID_1":42}""", "OBJECTID_1")]
    [InlineData("""{"OBJECTID":7}""", "FID")]
    [InlineData("""{"OBJECTID":null,"FID":7}""", "OBJECTID")]
    [InlineData("""{"OBJECTID":7}""", null)]
    public async Task PushAsync_AttributeIsNotTheObjectIdField_IsRefused(string ids, string? field)
    {
        var journal = new ClaimingChangeJournal([UpdateNameByAttributes("op-a", ids)]);
        var server = new RecordingFeatureServer();

        await PushByAttributeAsync(server, journal, field);

        Assert.Empty(server.Names);
        Assert.Equal(ClaimingChangeJournal.Status.Failed, journal.StatusOf("op-a"));
    }

    [Fact]
    public async Task PushAsync_ObjectIdFieldCannotBeRead_HoldsTheUpdate()
    {
        var journal = new ClaimingChangeJournal([UpdateNameByAttribute("op-a", "OBJECTID", 42), UpdateName("op-b", 42, "second")]);
        var server = new RecordingFeatureServer();
        var queries = new FakeQueryClient { PagesError = new HttpRequestException("connection dropped") };

        await CreateEngine(queries, server, new FakeOfflineStore(), journal).PushAsync(PackageId);

        Assert.Empty(server.Names);
        Assert.Equal(ClaimingChangeJournal.Status.Held, journal.StatusOf("op-a"));
    }

    [Fact]
    public async Task PushAsync_SourceCannotBeQueried_RefusesOnlyThatUpdate()
    {
        var journal = new ClaimingChangeJournal([UpdateNameByAttribute("op-a", "OBJECTID", 42), UpdateName("op-b", 43, "other")]);
        var server = new RecordingFeatureServer();
        var queries = new FakeQueryClient { PagesError = new ArgumentException("The source has no layer ID.") };

        var result = await CreateEngine(queries, server, new FakeOfflineStore(), journal).PushAsync(PackageId);

        Assert.Equal(ClaimingChangeJournal.Status.Failed, journal.StatusOf("op-a"));
        Assert.Equal("other", server.Names["43"]);
        var reason = Assert.Single(result.Failures).Reason;
        Assert.Contains("query client", reason, StringComparison.Ordinal);
        Assert.Contains("The source has no layer ID.", reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PullAsync_UnsentUpdateNamedByACustomField_DoesNotDelayRemovals()
    {
        var local = new LocalNameStore([]);
        await PullNamesAsync(local, [], ServerPage([1, 2, 3]));

        await PullNamesAsync(local, [UpdateNameByAttribute("op-a", "parcel_no", 2)], ServerPage([1]) with { ObjectIdFieldName = "parcel_no" });

        Assert.Equal(["1", "2"], local.Names.Keys.Order());
    }

    [Theory]
    [InlineData("""{"OBJECTID":7,"parcel_no":2}""", "parcel_no")]
    [InlineData("""{"FID":900,"OBJECTID":2}""", "OBJECTID")]
    [InlineData("""{"FID":900,"OBJECTID":2}""", null)]
    public async Task PullAsync_UnsentUpdateWithTwoIdAttributes_KeepsTheLocalValue(string ids, string? pageField)
    {
        var local = new LocalNameStore([]);
        local.Names["2"] = "local 2";

        await PullNamesAsync(local, [UpdateNameByAttributes("op-a", ids)], ServerPage([2]) with { ObjectIdFieldName = pageField });

        Assert.Equal("local 2", local.Names["2"]);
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

    private static FeatureEditFeature AddedFeature(long? objectId, long? attribute) => new()
    {
        ObjectId = objectId,
        Attributes = attribute is { } id ? new Dictionary<string, JsonElement> { ["OBJECTID"] = JsonSerializer.SerializeToElement(id) } : [],
    };

    private static Task<OfflinePushResult> PushByAttributeAsync(
        IHonuaFeatureEditClient server, IOfflineChangeJournal journal, string? objectIdField)
    {
        var queries = new FakeQueryClient();
        queries.Pages.Enqueue(new FeatureQueryResult { ObjectIdFieldName = objectIdField });
        return CreateEngine(queries, server, new FakeOfflineStore(), journal).PushAsync(PackageId);
    }

    private static OfflineChangeJournalEntry UpdateNameByAttribute(string operationId, string field, long objectId)
        => UpdateNameByAttributes(operationId, $$"""{"{{field}}":{{objectId}}}""");

    private static OfflineChangeJournalEntry UpdateNameByAttributes(string operationId, string ids)
    {
        var update = UpdateName(operationId, objectId: 0, "by attribute");
        var attributes = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(ids)!
            .Concat(update.Feature!.Attributes)
            .ToDictionary();
        return update with { Feature = new FeatureEditFeature { Attributes = attributes } };
    }
}
