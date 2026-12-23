// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;
using Polly.CircuitBreaker;
using Polly.Timeout;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    public static TheoryData<Exception> FailuresAfterWhichAnAddMayExist() =>
    [
        new HttpRequestException(HttpRequestError.ResponseEnded, "The reply was lost."),
        new HttpRequestException("The connection was reset."),
        new TimeoutException("The reply did not arrive."),
        new HonuaHttpException("The reply was lost.", new HttpRequestException("The connection was reset.")),
        HttpFailure(HttpStatusCode.BadGateway),
        HttpFailure(HttpStatusCode.GatewayTimeout),
        new InvalidOperationException("The upload failed.", HttpFailure(HttpStatusCode.BadGateway)),
        new TimeoutRejectedException("The reply took too long."),
        new IOException("The connection was reset."),
        ClientFailure(HonuaFailureKind.Transport, "circuit_open", HttpStatusCode.BadGateway),
    ];

    [Theory]
    [MemberData(nameof(FailuresAfterWhichAnAddMayExist), DisableDiscoveryEnumeration = true)]
    public async Task PushAsync_UnkeyedAddWhoseReplyIsLost_RequiresReviewInsteadOfAddingAgain(Exception failure)
    {
        var journal = new RecordingUploadJournal(CreateOperation(OfflineEditOperationKind.Add));
        var engine = CreateEngine(
            new FakeQueryClient(), new FakeEditClient { ApplyError = failure }, new FakeOfflineStore(), journal);

        await engine.PushAsync(PackageId);

        Assert.True(Assert.Single(journal.Conflicts).Error?.CommitUnknown);
        Assert.Empty(journal.RetryCheckpoints);
    }

    public static TheoryData<Exception> FailuresBeforeTheServerAppliedAnything() =>
    [
        new HttpRequestException(HttpRequestError.ConnectionError, "The server refused the connection."),
        new HttpRequestException(HttpRequestError.NameResolutionError, "The host is unknown."),
        new HttpRequestException("No connection.", new SocketException((int)SocketError.ConnectionRefused)),
        new HonuaHttpException("No connection.", new HttpRequestException(HttpRequestError.ConnectionError, "No connection.")),
        HttpFailure(HttpStatusCode.Unauthorized),
        HttpFailure(HttpStatusCode.TooManyRequests),
        HttpFailure(HttpStatusCode.ServiceUnavailable),
        HttpFailure(HttpStatusCode.NotImplemented),
        ClientFailure(HonuaFailureKind.Transport, "circuit_open"),
        ClientFailure(HonuaFailureKind.Authentication, "token_unavailable"),
        new InvalidOperationException("The upload failed.", ClientFailure(HonuaFailureKind.Transport, "circuit_open")),
        new BrokenCircuitException("Requests are paused."),
    ];

    private static HonuaHttpException ClientFailure(HonuaFailureKind kind, string code, HttpStatusCode? status = null)
        => new("The request failed.", new HonuaHttpFailure
        {
            StatusCode = status,
            Receipt = new HonuaFailureReceipt { Kind = kind, Code = code, Retryable = true },
        });

    [Theory]
    [MemberData(nameof(FailuresBeforeTheServerAppliedAnything), DisableDiscoveryEnumeration = true)]
    public async Task PushAsync_UnkeyedAddThatWasNotApplied_StaysQueued(Exception failure)
    {
        var journal = new RecordingUploadJournal(CreateOperation(OfflineEditOperationKind.Add));
        var engine = CreateEngine(
            new FakeQueryClient(), new FakeEditClient { ApplyError = failure }, new FakeOfflineStore(), journal);

        await engine.PushAsync(PackageId);

        Assert.Single(journal.RetryCheckpoints);
        Assert.Empty(journal.Conflicts);
    }

    [Fact]
    public async Task PushAsync_CanceledWhileAnUnkeyedAddIsUnderway_RequiresReviewInsteadOfAddingAgain()
    {
        using var cancellation = new CancellationTokenSource();
        var journal = new ClaimingChangeJournal([CreateOperation(OfflineEditOperationKind.Add)]);
        var conflicts = new FakeConflictStore();
        var engine = CreateEngine(
            new FakeQueryClient(), new CancelingClient(cancellation), new FakeOfflineStore(), journal, conflictStore: conflicts);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.PushAsync(PackageId, cancellation.Token));

        Assert.Equal(ClaimingChangeJournal.Status.Conflict, journal.StatusOf("op-1"));
        Assert.Single(conflicts.Conflicts);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PushAsync_CanceledUnkeyedAdd_IsReviewedOnlyWhenItWasSent(bool notSent)
    {
        using var cancellation = new CancellationTokenSource();
        var journal = new ClaimingChangeJournal([CreateOperation(OfflineEditOperationKind.Add)]);
        var error = new FeatureEditError { NotSent = notSent, CommitUnknown = !notSent };
        var client = new CancelingClient(cancellation)
        {
            Results = new FeatureEditResponse { AddResults = [new FeatureEditResult { Error = error }] },
        };
        var engine = CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.PushAsync(PackageId, cancellation.Token));

        Assert.Equal(notSent ? ClaimingChangeJournal.Status.Pending : ClaimingChangeJournal.Status.Conflict, journal.StatusOf("op-1"));
    }

    private sealed class CancelingClient(CancellationTokenSource cancellation) : FakeEditClient, IHonuaFeatureEditClient
    {
        public FeatureEditResponse? Results { get; init; }

        Task<FeatureEditResponse> IHonuaFeatureEditClient.ApplyEditsAsync(
            FeatureEditRequest request, CancellationToken cancellationToken)
        {
            cancellation.Cancel();
            throw Results is null
                ? new OperationCanceledException(cancellationToken)
                : new FeatureEditCanceledException(Results, cancellationToken);
        }
    }

    [Fact]
    public async Task PushAsync_FirstAttemptOfAKeyedAddIsStillRunning_StaysQueued()
    {
        var journal = new RecordingUploadJournal(CreateOperation(OfflineEditOperationKind.Add));
        var client = new FailingKeyedClient(HttpFailure(HttpStatusCode.Conflict));
        var engine = CreateEngine(
            new FakeQueryClient(), client, new FakeOfflineStore(), journal,
            options: new OfflineSyncEngineOptions { ConflictStrategy = OfflineConflictStrategy.ClientWins });

        await engine.PushAsync(PackageId);

        Assert.Single(client.Keys);
        Assert.Single(journal.RetryCheckpoints);
        Assert.Empty(journal.Conflicts);
    }

    [Theory]
    [InlineData(HonuaFailureKind.Conflict, OfflineEditOperationKind.Update, OfflineConflictStrategy.ServerWins)]
    [InlineData(HonuaFailureKind.Conflict, OfflineEditOperationKind.Delete, OfflineConflictStrategy.ClientWins)]
    [InlineData(HonuaFailureKind.Authorization, OfflineEditOperationKind.Add, OfflineConflictStrategy.ManualReview)]
    [InlineData(HonuaFailureKind.Validation, OfflineEditOperationKind.Update, OfflineConflictStrategy.ManualReview)]
    public async Task PushAsync_KeyedEditIsRefusedAfterALostReply_StaysQueuedUnderItsKey(
        HonuaFailureKind kind, OfflineEditOperationKind operation, OfflineConflictStrategy strategy)
    {
        var journal = new RecordingUploadJournal(CreateOperation(operation));
        var client = new FailingKeyedClient(new HonuaHttpException("The repeated edit is refused.", new HonuaHttpFailure
        {
            Receipt = new HonuaFailureReceipt { Kind = kind, WriteMayHaveCommitted = true },
        }));
        var engine = CreateEngine(
            new FakeQueryClient(), client, new FakeOfflineStore(), journal,
            options: new OfflineSyncEngineOptions { ConflictStrategy = strategy });

        await engine.PushAsync(PackageId);

        Assert.Single(client.Keys);
        Assert.Single(journal.RetryCheckpoints);
        Assert.Empty(journal.Conflicts);
        Assert.Empty(journal.Failed);
        Assert.Empty(journal.Succeeded);
    }

    private sealed class FailingKeyedClient(Exception failure) : FakeEditClient, IHonuaIdempotentFeatureEditClient
    {
        public List<string> Keys { get; } = [];

        public Task<FeatureEditResponse> ApplyIdempotentEditsAsync(
            FeatureEditRequest request, string idempotencyKey, CancellationToken cancellationToken = default)
        {
            Keys.Add(idempotencyKey);
            throw failure;
        }
    }
}
