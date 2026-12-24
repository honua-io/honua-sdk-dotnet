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
        Assert.Equal(operation, conflict.LocalOperation);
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

    [Theory]
    [InlineData("request", OfflineEditOperationKind.Update)]
    [InlineData("feature", OfflineEditOperationKind.Update)]
    [InlineData("geometry", OfflineEditOperationKind.Update)]
    [InlineData("geometry", OfflineEditOperationKind.Add)]
    public async Task PushAsync_EditThatTheClientRefusesToSend_IsNotRetried(string parameterName, OfflineEditOperationKind kind)
    {
        var journal = new RecordingUploadJournal(CreateOperation(kind));
        var client = new FakeEditClient { ApplyError = new ArgumentException("The value is not valid.", parameterName) };
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal);

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.FatalFailures);
        Assert.Empty(journal.RetryCheckpoints);
        Assert.Empty(journal.Conflicts);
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
            CreateOperationOnOtherFeature(OfflineEditOperationKind.Add),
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

    [Theory]
    [InlineData(typeof(TimeoutException))]
    [InlineData(typeof(OperationCanceledException))]
    public async Task PushAsync_ConflictCopyFails_KeepsRecordedConflictAndReleasesLaterClaims(Type failure)
    {
        using var cancellation = new CancellationTokenSource();
        var conflicts = new FakeConflictStore
        {
            OnSave = failure == typeof(OperationCanceledException) ? cancellation.Cancel : () => throw new TimeoutException(),
        };
        var client = new FakeEditClient();
        client.Responses.Enqueue(new FeatureEditResponse());
        client.Responses.Enqueue(new FeatureEditResponse { UpdateResults = [new FeatureEditResult { Succeeded = true }] });
        var journal = new FakeChangeJournal([
            CreateOperation(OfflineEditOperationKind.Add),
            CreateOperationOnOtherFeature(OfflineEditOperationKind.Update),
        ]);
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal, conflicts);

        var error = await Record.ExceptionAsync(() => engine.PushAsync("field-area-1", cancellation.Token));
        Assert.IsAssignableFrom(failure, error);
        Assert.Equal("op-1", Assert.Single(journal.Conflicts).OperationId);
        Assert.Equal(["op-2"], journal.PendingMarks);
        Assert.Empty(journal.RetryCheckpoints);
        Assert.Empty(journal.Failed);

        var second = await engine.PushAsync("field-area-1");
        Assert.Equal(1, second.Succeeded);
        Assert.Equal(["op-2"], journal.Succeeded);
        Assert.Single(client.Requests.SelectMany(request => request.Adds));
    }

    [Theory]
    [InlineData(409, OfflineConflictStrategy.ManualReview)]
    [InlineData(409, OfflineConflictStrategy.ClientWins)]
    [InlineData(409, OfflineConflictStrategy.ServerWins)]
    [InlineData(503, OfflineConflictStrategy.ManualReview)]
    [InlineData(503, OfflineConflictStrategy.ClientWins)]
    [InlineData(503, OfflineConflictStrategy.ServerWins)]
    [InlineData(null, OfflineConflictStrategy.ClientWins)]
    public async Task PushAsync_AcceptedAddAndSeparateFailure_NeverReplays(int? batchError, OfflineConflictStrategy strategy)
    {
        var journal = new RecordingUploadJournal(CreateOperation(OfflineEditOperationKind.Add));
        var client = new FakeEditClient();
        var accepted = new FeatureEditResult { Succeeded = true, ObjectId = 42 };
        var rejected = new FeatureEditError { Code = batchError ?? 409, Message = "batch rejected" };
        client.Responses.Enqueue(new FeatureEditResponse
        {
            AddResults = batchError.HasValue ? [accepted] : [accepted, new FeatureEditResult { Error = rejected }],
            Error = batchError.HasValue ? rejected : null,
        });
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal,
            options: new OfflineSyncEngineOptions { ConflictStrategy = strategy });

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.Conflicts);
        Assert.Same(rejected, Assert.Single(journal.Conflicts).Error);
        Assert.Single(client.Requests);
        Assert.Empty(journal.RetryCheckpoints);
        Assert.Empty(journal.Uploads);
        Assert.Empty(journal.Succeeded);
        Assert.Empty(journal.Failed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("request")]
    public async Task PushAsync_ResponseMappingArgumentError_AvoidsDefinitiveAddRejection(string? parameterName)
    {
        var journal = new RecordingUploadJournal(CreateOperation(OfflineEditOperationKind.Add));
        var client = new FakeEditClient { ApplyError = new ArgumentException("Duplicate response handle.", parameterName) };
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal);

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.Conflicts);
        Assert.True(Assert.Single(journal.Conflicts).Error?.CommitUnknown);
        Assert.Empty(journal.Failed);
        Assert.Empty(journal.RetryCheckpoints);
    }

    [Theory]
    [InlineData(42L, 42L)]
    [InlineData(42L, 77L)]
    [InlineData(42L, null)]
    public async Task PushAsync_UnmatchedDeleteIds_RetriesThenAcceptsReorderedIds(long firstId, long? secondId)
    {
        var operation = CreateOperation(OfflineEditOperationKind.Delete) with { DeleteObjectIds = [42, 99] };
        var journal = new RecordingUploadJournal(operation);
        var client = new FakeEditClient();
        var first = new FeatureEditResult { Succeeded = true, ObjectId = firstId };
        var second = new FeatureEditResult { Succeeded = true, ObjectId = secondId };
        client.Responses.Enqueue(new FeatureEditResponse { DeleteResults = [first, second] });
        client.Responses.Enqueue(new FeatureEditResponse { DeleteResults = [second with { ObjectId = 99 }, first] });
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal);

        Assert.Equal(1, (await engine.PushAsync("field-area-1")).RetryableFailures);
        Assert.Empty(journal.Uploads);
        Assert.Equal(1, (await engine.PushAsync("field-area-1")).Succeeded);
        Assert.Single(journal.Uploads);
    }

    [Fact]
    public async Task PushAsync_NumericDeleteReceipt_AcceptsLeadingZeros()
    {
        var operation = CreateOperation(OfflineEditOperationKind.Delete) with { DeleteIds = ["0042"], DeleteObjectIds = [] };
        var journal = new RecordingUploadJournal(operation);
        var client = new FakeEditClient();
        var receipt = new FeatureEditResult { Succeeded = true, ObjectId = 42, Id = "42" };
        client.Responses.Enqueue(new FeatureEditResponse { DeleteResults = [receipt] });
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal);

        Assert.Equal(1, (await engine.PushAsync("field-area-1")).Succeeded);
        Assert.Single(journal.Uploads);
        Assert.Empty(journal.RetryCheckpoints);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(99L)]
    public async Task PushAsync_StringDeleteReceipt_RequiresLeadingZeros(long? additionalObjectId)
    {
        var operation = CreateOperation(OfflineEditOperationKind.Delete) with
        {
            DeleteIds = ["0042"],
            DeleteObjectIds = additionalObjectId.HasValue ? [additionalObjectId.Value] : [],
        };
        var journal = new RecordingUploadJournal(operation);
        var client = new FakeEditClient();
        var wrongId = new FeatureEditResult { Succeeded = true, Id = "42" };
        var exactId = wrongId with { Id = "0042" };
        var numeric = operation.DeleteObjectIds.Select(id => new FeatureEditResult { Succeeded = true, ObjectId = id }).ToArray();
        client.Responses.Enqueue(new FeatureEditResponse { DeleteResults = [wrongId, .. numeric] });
        client.Responses.Enqueue(new FeatureEditResponse { DeleteResults = [.. numeric, exactId] });
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal);

        Assert.Equal(1, (await engine.PushAsync("field-area-1")).RetryableFailures);
        Assert.Empty(journal.Uploads);
        Assert.Equal(1, (await engine.PushAsync("field-area-1")).Succeeded);
        Assert.Single(journal.Uploads);
    }

    [Fact]
    public async Task PushAsync_DuplicateStringDeleteIds_ChecksMultiplicity()
    {
        var operation = CreateOperation(OfflineEditOperationKind.Delete) with
        {
            DeleteIds = ["park-a", "park-a", "park-b"],
            DeleteObjectIds = [],
        };
        var journal = new RecordingUploadJournal(operation);
        var client = new FakeEditClient();
        var first = new FeatureEditResult { Succeeded = true, Id = "park-a" };
        var second = new FeatureEditResult { Succeeded = true, Id = "park-b" };
        client.Responses.Enqueue(new FeatureEditResponse { DeleteResults = [first, second, second] });
        client.Responses.Enqueue(new FeatureEditResponse { DeleteResults = [second, first, first] });
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal);

        Assert.Equal(1, (await engine.PushAsync("field-area-1")).RetryableFailures);
        Assert.Empty(journal.Uploads);
        Assert.Equal(1, (await engine.PushAsync("field-area-1")).Succeeded);
        Assert.Single(journal.Uploads);
    }
}
