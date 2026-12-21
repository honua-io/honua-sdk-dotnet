// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    [Theory]
    [InlineData(OfflineConflictStrategy.ManualReview)]
    [InlineData(OfflineConflictStrategy.ServerWins)]
    [InlineData(OfflineConflictStrategy.ClientWins)]
    public async Task PushAsync_UnconfirmedUnkeyedAdd_RequiresReconciliation(OfflineConflictStrategy strategy)
    {
        var client = new FakeEditClient();
        client.Responses.Enqueue(new FeatureEditResponse());
        var operation = CreateOperation(OfflineEditOperationKind.Add);
        var journal = new RecordingUploadJournal(operation);
        var conflicts = new FakeConflictStore();
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal, conflicts,
            new OfflineSyncEngineOptions { ConflictStrategy = strategy });

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(0, result.Succeeded);
        Assert.Equal(1, result.Conflicts);
        Assert.Single(Assert.Single(client.Requests).Adds);
        Assert.Empty(journal.Uploads);
        Assert.Empty(journal.Succeeded);
        Assert.Empty(journal.RetryCheckpoints);
        var conflict = Assert.Single(journal.Conflicts);
        Assert.Same(operation, conflict.LocalOperation);
        Assert.Contains("Reconcile the add", conflict.Reason);
        Assert.Same(conflict, Assert.Single(conflicts.Conflicts));
    }

    [Fact]
    public async Task PushAsync_UnkeyedAddWithConflictingSuccessAndError_RequiresReconciliation()
    {
        var journal = new RecordingUploadJournal(CreateOperation(OfflineEditOperationKind.Add));
        var client = new FakeEditClient();
        client.Responses.Enqueue(new FeatureEditResponse { AddResults = [ContradictoryResult()] });
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal,
            options: new OfflineSyncEngineOptions { ConflictStrategy = OfflineConflictStrategy.ClientWins });

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.Conflicts);
        Assert.Contains("Reconcile the add", Assert.Single(journal.Conflicts).Reason);
        Assert.Empty(journal.Uploads);
        Assert.Empty(journal.RetryCheckpoints);
        Assert.Single(client.Requests);
    }

    [Fact]
    public async Task PushAsync_UpdateWithConflictingSuccessAndError_RetriesIncompleteReceipt()
    {
        var journal = new RecordingUploadJournal(CreateOperation(OfflineEditOperationKind.Update));
        var client = new FakeEditClient();
        client.Responses.Enqueue(new FeatureEditResponse { UpdateResults = [ContradictoryResult()] });
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal);

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.RetryableFailures);
        Assert.Contains("complete edit receipt", Assert.Single(journal.RetryCheckpoints).Reason);
        Assert.Empty(journal.Uploads);
    }

    private static FeatureEditResult ContradictoryResult() => new()
    {
        Succeeded = true,
        ObjectId = 42,
        Error = new FeatureEditError { Code = 409, Message = "version changed" },
    };

    [Fact]
    public async Task PushAsync_ProviderValidationFailure_MarksOnlyTheInvalidOperationFailed()
    {
        var journal = new FakeChangeJournal([
            CreateOperation(OfflineEditOperationKind.Update),
            CreateOperation(OfflineEditOperationKind.Add) with { OperationId = "op-2" },
        ]);
        var client = new InvalidUpdateClient();
        client.Responses.Enqueue(new FeatureEditResponse { AddResults = [new FeatureEditResult { Succeeded = true }] });
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal);

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.FatalFailures);
        Assert.Equal(1, result.Succeeded);
        Assert.Contains("OBJECTID", journal.Failed["op-1"]);
        Assert.Equal(["op-2"], journal.Succeeded);
        Assert.Empty(journal.RetryCheckpoints);
    }

    private sealed class InvalidUpdateClient : FakeEditClient, IHonuaFeatureEditClient
    {
        Task<FeatureEditResponse> IHonuaFeatureEditClient.ApplyEditsAsync(
            FeatureEditRequest request, CancellationToken cancellationToken)
            => request.Updates.Count > 0
                ? throw new ArgumentException("The OBJECTID attribute must match the update's object ID.", nameof(request))
                : ApplyEditsAsync(request, cancellationToken);
    }

    [Fact]
    public async Task PushAsync_UnkeyedUpdate_RequiresMatchingResultType()
    {
        var journal = new RecordingUploadJournal(CreateOperation(OfflineEditOperationKind.Update));
        var client = new FakeEditClient();
        client.Responses.Enqueue(new FeatureEditResponse
        {
            AddResults = [new FeatureEditResult { Succeeded = true }],
        });
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal);

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.RetryableFailures);
        Assert.Contains("complete edit receipt", Assert.Single(journal.RetryCheckpoints).Reason);
        Assert.Empty(journal.Uploads);
    }

    [Fact]
    public async Task PushAsync_UnkeyedDelete_RequiresOneResultForEveryStringAndNumericId()
    {
        var operation = CreateOperation(OfflineEditOperationKind.Delete) with { DeleteIds = ["park-99"] };
        var journal = new RecordingUploadJournal(operation);
        var client = new FakeEditClient();
        var first = new FeatureEditResult { Succeeded = true, ObjectId = 42 };
        var second = new FeatureEditResult { Succeeded = true, Id = "park-99" };
        client.Responses.Enqueue(new FeatureEditResponse { DeleteResults = [first] });
        client.Responses.Enqueue(new FeatureEditResponse { DeleteResults = [first, second] });
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal);

        Assert.Equal(1, (await engine.PushAsync("field-area-1")).RetryableFailures);
        Assert.Empty(journal.Uploads);
        Assert.Equal(1, (await engine.PushAsync("field-area-1")).Succeeded);
        Assert.Equal(2, Assert.Single(journal.Uploads).Response.DeleteResults.Count);
    }

    [Fact]
    public async Task PushAsync_UnsupportedForcedUpdate_PreservesConflictAndContinues()
    {
        var client = new FakeEditClient { RejectForceWrite = true };
        var error = new FeatureEditError { Code = 409, Message = "version changed" };
        client.Responses.Enqueue(new FeatureEditResponse
        {
            UpdateResults = [new FeatureEditResult { Error = error }],
        });
        client.Responses.Enqueue(new FeatureEditResponse
        {
            AddResults = [new FeatureEditResult { Succeeded = true, ObjectId = 55 }],
        });
        var journal = new FakeChangeJournal([
            CreateOperation(OfflineEditOperationKind.Update),
            CreateOperation(OfflineEditOperationKind.Add) with { OperationId = "op-2" },
        ]);
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal,
            options: new OfflineSyncEngineOptions { ConflictStrategy = OfflineConflictStrategy.ClientWins });

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.Conflicts);
        Assert.Equal(1, result.Succeeded);
        Assert.True(client.Requests[1].ForceWrite);
        Assert.Single(client.Requests[2].Adds);
        var conflict = Assert.Single(journal.Conflicts);
        Assert.Equal("op-1", conflict.OperationId);
        Assert.Same(error, conflict.Error);
        Assert.Equal(error.Message, conflict.Reason);
        Assert.Equal(["op-2"], journal.Succeeded);
    }
}
