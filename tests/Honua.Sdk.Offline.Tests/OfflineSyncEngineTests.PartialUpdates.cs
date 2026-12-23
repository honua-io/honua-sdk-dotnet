// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.Testing;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    [Fact]
    public async Task PushAsync_RetriesIncompleteUpdateThenPreservesTheChangedFieldsInManualReview()
    {
        var journal = new FakeChangeJournal([UpdateClearingTheName()]);
        var editClient = new FakeEditClient();
        editClient.Responses.Enqueue(new FeatureEditResponse());
        editClient.Responses.Enqueue(ConflictingUpdate("stale edit"));
        var engine = CreateEngine(new FakeQueryClient(), editClient, new FakeOfflineStore(), journal,
            options: new OfflineSyncEngineOptions { ConflictStrategy = OfflineConflictStrategy.ManualReview });

        Assert.Equal(1, (await engine.PushAsync("field-area-1")).RetryableFailures);
        Assert.Equal(1, (await engine.PushAsync("field-area-1")).Conflicts);
        Assert.Empty(journal.Succeeded);
        var conflict = Assert.Single(journal.Conflicts);
        Assert.Equal(409, conflict.Error?.Code);
        var update = Assert.Single(editClient.Requests[0].Updates);
        Assert.Equal(42, update.ObjectId);
        Assert.Equal(JsonValueKind.Null, update.Attributes["name"].ValueKind);
        Assert.Same(update, conflict.LocalOperation.Feature);
    }

    [Fact]
    public async Task PushAsync_PreservesOriginalUpdateConflictWhenForceWriteIsUnsupported()
    {
        var journal = new FakeChangeJournal([UpdateClearingTheName()]);
        var client = new FakeEditClient { RejectForceWrite = true };
        client.Responses.Enqueue(ConflictingUpdate("version changed"));
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal,
            options: new OfflineSyncEngineOptions { ConflictStrategy = OfflineConflictStrategy.ClientWins });

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.Conflicts);
        Assert.True(client.Requests[1].ForceWrite);
        var conflict = Assert.Single(journal.Conflicts);
        Assert.Equal(409, conflict.Error?.Code);
        Assert.Equal("version changed", conflict.Reason);
        Assert.Equal(JsonValueKind.Null, conflict.LocalOperation.Feature!.Attributes["name"].ValueKind);
    }

    [Fact]
    public async Task PushAsync_OgcUpdate_SendsOnlyTheChangedFields()
    {
        var sent = new List<(HttpMethod Method, string Body)>();
        using var http = new HttpClient(new MockHttpHandler(async request =>
        {
            sent.Add((request.Method, await request.Content!.ReadAsStringAsync()));
            return new HttpResponseMessage(System.Net.HttpStatusCode.NoContent);
        }))
        {
            BaseAddress = new Uri("https://honua.test"),
        };
        var journal = new FakeChangeJournal([CreateOperation(OfflineEditOperationKind.Update)]);
        var engine = CreateEngine(new FakeQueryClient(), new HonuaOgcFeaturesClient(http), new FakeOfflineStore(), journal);

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.Succeeded);
        Assert.Equal((HttpMethod.Patch, """{"properties":{"name":"Ala Moana"}}"""), Assert.Single(sent));
    }

    [Theory]
    [InlineData(OfflineEditOperationKind.Add, HttpRequestError.ResponseEnded, 1, 0)]
    [InlineData(OfflineEditOperationKind.Update, HttpRequestError.ResponseEnded, 0, 1)]
    [InlineData(OfflineEditOperationKind.Add, HttpRequestError.ConnectionError, 0, 1)]
    public async Task PushAsync_OgcConnectionLost_ReviewsOnlyAnAddThatMayHaveBeenApplied(
        OfflineEditOperationKind kind, HttpRequestError failure, int expectedConflicts, int expectedRetries)
    {
        using var http = new HttpClient(new MockHttpHandler(_ => throw new HttpRequestException(failure, "lost")))
        {
            BaseAddress = new Uri("https://honua.test"),
        };
        var journal = new FakeChangeJournal([CreateOperation(kind)]);
        var engine = CreateEngine(new FakeQueryClient(), new HonuaOgcFeaturesClient(http), new FakeOfflineStore(), journal);

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal((expectedConflicts, expectedRetries), (result.Conflicts, result.RetryableFailures));
    }

    private static OfflineChangeJournalEntry UpdateClearingTheName()
        => CreateOperation(OfflineEditOperationKind.Update) with
        {
            Feature = CreateEditFeature() with
            {
                Attributes = new Dictionary<string, JsonElement> { ["name"] = JsonElement.Parse("null") },
            },
        };

    private static FeatureEditResponse ConflictingUpdate(string message) => new()
    {
        UpdateResults = [new FeatureEditResult { Error = new FeatureEditError { Code = 409, Message = message } }],
    };
}
