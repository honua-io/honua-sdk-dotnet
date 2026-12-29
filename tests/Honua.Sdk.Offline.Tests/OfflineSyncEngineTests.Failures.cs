// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Runtime.CompilerServices;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.MethodNotAllowed)]
    public async Task PushAsync_ServerRejectsFirstEdit_MarksItRejectedAndSendsTheNext(HttpStatusCode status)
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first"), UpdateName("op-b", 43, "second")]);
        var server = new RecordingFeatureServer();
        server.FailOnce("op-a", HttpFailure(status));

        var result = await PushAsync(server, journal);

        Assert.Equal(1, result.FatalFailures);
        Assert.False(Assert.Single(result.Failures).Retryable);
        Assert.Equal(ClaimingChangeJournal.Status.Failed, journal.StatusOf("op-a"));
        Assert.Equal("second", server.Names["43"]);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(11)]
    [InlineData(12)]
    public async Task PushAsync_GrpcServerRejectsTheEdit_MarksItRejected(int protocolCode)
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first")]);
        var server = new RecordingFeatureServer();
        server.FailOnce("op-a", new ProtocolCodeException(protocolCode));

        await PushAsync(server, journal);

        Assert.Equal(ClaimingChangeJournal.Status.Failed, journal.StatusOf("op-a"));
    }

    [Theory]
    [InlineData(1004, ClaimingChangeJournal.Status.Conflict)]
    [InlineData(3002, ClaimingChangeJournal.Status.Conflict)]
    [InlineData(1005, ClaimingChangeJournal.Status.Held)]
    [InlineData(3003, ClaimingChangeJournal.Status.Held)]
    [InlineData(1006, ClaimingChangeJournal.Status.Failed)]
    [InlineData(1009, ClaimingChangeJournal.Status.Held)]
    [InlineData(3005, ClaimingChangeJournal.Status.Held)]
    public async Task PushAsync_ErrorCodeInASuccessStatus_IsClassifiedByCode(int code, object expected)
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first")]);
        var server = new RecordingFeatureServer();
        server.FailOnce("op-a", new ProtocolCodeException(code, httpStatus: 200));

        await PushAsync(server, journal);

        Assert.Equal(expected, journal.StatusOf("op-a"));
    }

    [Fact]
    public async Task PushAsync_ServerUnavailable_RecordsTheRetryTimeFromTheGivenClock()
    {
        var journal = new FakeChangeJournal([CreateOperation(OfflineEditOperationKind.Update)]);
        var edits = new FakeEditClient { ApplyError = new HonuaHttpException("unavailable") };
        var options = new OfflineSyncEngineOptions { Clock = new StoppedClock(), RetryDelay = TimeSpan.FromMinutes(5) };

        await CreateEngine(new FakeQueryClient(), edits, new FakeOfflineStore(), journal, options: options).PushAsync(PackageId);

        Assert.Equal(StoppedClock.Now.AddMinutes(5), Assert.Single(journal.RetryCheckpoints).RetryAfterUtc);
    }

    private sealed class StoppedClock : TimeProvider
    {
        public static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task PushAsync_AddSucceedsWithAnUnreadableResponse_RequiresReviewInsteadOfAddingAgain()
    {
        var add = CreateOperation(OfflineEditOperationKind.Add);
        var journal = new ClaimingChangeJournal([add]);
        var server = new FakeEditClient { ApplyError = HttpFailure(HttpStatusCode.OK) };

        await PushAsync(server, journal);

        Assert.Equal(ClaimingChangeJournal.Status.Conflict, journal.StatusOf(add.OperationId));
    }

    public static TheoryData<Exception> FailuresThatSayNothingAboutTheEdit() =>
    [
        new TaskCanceledException("The request timed out.", new TimeoutException()),
        HttpFailure(HttpStatusCode.Unauthorized),
        HttpFailure(HttpStatusCode.Forbidden),
        HttpFailure(HttpStatusCode.ProxyAuthenticationRequired),
        HttpFailure(HttpStatusCode.ServiceUnavailable),
        HttpFailure(HttpStatusCode.MovedPermanently),
        HttpFailure(HttpStatusCode.Locked),
        new ProtocolCodeException(protocolCode: 2),
    ];

    [Theory]
    [MemberData(nameof(FailuresThatSayNothingAboutTheEdit), DisableDiscoveryEnumeration = true)]
    public async Task PushAsync_TransientFailure_HoldsTheEditAndSendsTheNext(Exception failure)
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first"), UpdateName("op-b", 43, "second")]);
        var server = new RecordingFeatureServer();
        server.FailOnce("op-a", failure);

        var result = await PushAsync(server, journal);

        Assert.True(Assert.Single(result.Failures).Retryable);
        Assert.Equal(ClaimingChangeJournal.Status.Held, journal.StatusOf("op-a"));
        Assert.Equal("second", server.Names["43"]);
    }

    [Fact]
    public async Task PushAsync_ServerAnswersThatTheFeatureIsLocked_StopsAtTheAttemptLimit()
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first")]);
        var client = new CountingClient(() => new FeatureEditResponse
        {
            UpdateResults = [new FeatureEditResult { Error = new FeatureEditError { Code = 1005, Message = "feature locked" } }],
        });
        var engine = CreateEngine(
            new FakeQueryClient(), client, new FakeOfflineStore(), journal,
            options: new OfflineSyncEngineOptions { MaxAttempts = 3 });

        for (var run = 0; run < 5; run++)
        {
            await engine.PushAsync(PackageId);
            journal.ReleaseHeldEdits();
        }

        Assert.Equal(3, client.Attempts);
        Assert.Equal(ClaimingChangeJournal.Status.Failed, journal.StatusOf("op-a"));
        Assert.Contains("feature locked", Assert.Single(await journal.GetFailedAsync(PackageId)).Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PushAsync_ServerForbidsTheFeature_FailsAtTheAttemptLimit()
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first")]);
        var server = new RecordingFeatureServer();
        server.Reject("op-a", new FeatureEditError { Code = 403, Message = "Not your feature" });
        var engine = CreateEngine(
            new FakeQueryClient(), server, new FakeOfflineStore(), journal, options: new OfflineSyncEngineOptions { MaxAttempts = 2 });

        await engine.PushAsync(PackageId);
        Assert.Equal(ClaimingChangeJournal.Status.Held, journal.StatusOf("op-a"));
        journal.ReleaseHeldEdits();
        await engine.PushAsync(PackageId);

        Assert.Contains("Not your feature", Assert.Single(await journal.GetFailedAsync(PackageId)).Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PushAsync_ClientThrowsARefusal_GivesTheMessagesWithoutAStackTrace()
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first")]);
        var server = new ThrowingClient(() => HttpFailure(HttpStatusCode.BadRequest));

        await PushAsync(server, journal);

        Assert.Equal("request failed", Assert.Single(await journal.GetFailedAsync(PackageId)).Reason);
    }

    public static TheoryData<FeatureEditError> ItemErrorsOfAnOutage() =>
    [
        new FeatureEditError { Code = 401 },
        new FeatureEditError { Code = 429 },
        new FeatureEditError { Code = 498 },
        new FeatureEditError { Code = 500 },
        new FeatureEditError { Code = 503 },
        new FeatureEditError { Code = 507 },
        new FeatureEditError { NotSent = true },
    ];

    [Theory]
    [MemberData(nameof(ItemErrorsOfAnOutage), DisableDiscoveryEnumeration = true)]
    public async Task PushAsync_ItemErrorOfAnOutage_UsesUpNoAttempt(FeatureEditError error)
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first")]);
        var server = new RecordingFeatureServer();
        server.Reject("op-a", error);

        await PushAsync(server, journal);

        Assert.Equal(ClaimingChangeJournal.Status.Held, journal.StatusOf("op-a"));
        Assert.Equal(0, Assert.Single(await journal.GetUnsentAsync(PackageId)).AttemptCount);
    }

    [Theory]
    [InlineData(1006, "Schedule conflicts with the closing date", ClaimingChangeJournal.Status.Failed)]
    [InlineData(409, "version changed", ClaimingChangeJournal.Status.Conflict)]
    [InlineData(412, "version changed", ClaimingChangeJournal.Status.Conflict)]
    [InlineData(1004, "version changed", ClaimingChangeJournal.Status.Conflict)]
    [InlineData(3002, "version changed", ClaimingChangeJournal.Status.Conflict)]
    [InlineData(1005, "feature locked", ClaimingChangeJournal.Status.Held)]
    [InlineData(3003, "feature locked", ClaimingChangeJournal.Status.Held)]
    [InlineData(1009, "commit outcome unknown", ClaimingChangeJournal.Status.Held)]
    [InlineData(3005, "commit outcome unknown", ClaimingChangeJournal.Status.Held)]
    [InlineData(1011, "object is missing", ClaimingChangeJournal.Status.Failed)]
    public async Task PushAsync_ItemError_IsClassifiedByCode(int code, string message, object expected)
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first")]);
        var server = new RecordingFeatureServer();
        server.Reject("op-a", new FeatureEditError { Code = code, Message = message });

        await PushAsync(server, journal);

        Assert.Equal(expected, journal.StatusOf("op-a"));
    }

    [Fact]
    public async Task PushAsync_ServerWins_ReportsAnUnrelatedConflictMessageAsRejected()
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first")]);
        var server = new RecordingFeatureServer();
        server.Reject("op-a", new FeatureEditError { Code = 1006, Message = "Schedule conflicts with the closing date" });
        var engine = CreateEngine(
            new FakeQueryClient(), server, new FakeOfflineStore(), journal,
            options: new OfflineSyncEngineOptions { ConflictStrategy = OfflineConflictStrategy.ServerWins });

        var result = await engine.PushAsync(PackageId);

        Assert.Equal(0, result.Succeeded);
        Assert.Equal(1, result.FatalFailures);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, false)]
    [InlineData(HttpStatusCode.Unauthorized, true)]
    [InlineData(HttpStatusCode.RequestTimeout, true)]
    public async Task PullAsync_OneSourceFails_ReportsItAndCompletesTheOthers(HttpStatusCode status, bool retryable)
    {
        var store = new FakeOfflineStore();
        var manifest = CreateManifest();
        manifest = manifest with { Sources = [ForCollection(manifest, "closed"), ForCollection(manifest, "open")] };
        var engine = CreateEngine(
            new OneFailingCollectionClient("closed", HttpFailure(status)), new FakeEditClient(), store, new FakeChangeJournal());

        var result = await engine.PullAsync(manifest);

        var failure = Assert.Single(result.Failures);
        Assert.Equal("closed", failure.SourceId);
        Assert.Equal(retryable, failure.Retryable);
        Assert.Equal("open", Assert.Single(store.Pages).SourceId);
    }

    [Fact]
    public async Task PullAsync_ClientTimeout_ReportsTheSourceAndCompletesTheOthers()
    {
        var store = new FakeOfflineStore();
        var manifest = CreateManifest();
        manifest = manifest with { Sources = [ForCollection(manifest, "slow"), ForCollection(manifest, "open")] };
        var engine = CreateEngine(
            new OneFailingCollectionClient("slow", new TaskCanceledException("The request timed out.")), new FakeEditClient(), store, new FakeChangeJournal());

        var result = await engine.PullAsync(manifest);

        Assert.True(Assert.Single(result.Failures).Retryable);
        Assert.Equal("open", Assert.Single(store.Pages).SourceId);
    }

    [Fact]
    public async Task PullAsync_CallerCancels_ThrowsOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        var store = new FakeOfflineStore();
        var engine = CreateEngine(
            new OneFailingCollectionClient("parks", new OperationCanceledException(), cancellation.Cancel), new FakeEditClient(), store, new FakeChangeJournal());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.PullAsync(CreateManifest(), cancellation.Token));
    }

    private static HonuaHttpException HttpFailure(HttpStatusCode status) =>
        new("request failed", new HonuaHttpFailure { StatusCode = status });

    private static OfflineSourceDescriptor ForCollection(OfflinePackageManifest manifest, string collectionId)
    {
        var template = manifest.Sources[0];
        return template with
        {
            SourceId = collectionId,
            Source = template.Source with { Locator = new SourceLocator { CollectionId = collectionId } },
        };
    }

#pragma warning disable CA1032 // Only the status and the protocol code matter to these tests.
    private sealed class ProtocolCodeException(int protocolCode, int? httpStatus = null) : HonuaException("request failed")
#pragma warning restore CA1032
    {
        public override int? HttpStatus => httpStatus;

        public override HonuaFailureReceipt FailureReceipt { get; } = new() { ProtocolCode = $"{protocolCode}" };
    }

    private sealed class CountingClient(Func<FeatureEditResponse> answer) : IHonuaFeatureEditClient
    {
        public int Attempts { get; private set; }

        public string ProviderName => FeatureProtocolIds.OgcFeatures;

        public FeatureEditCapabilities EditCapabilities { get; } = new() { SupportsUpdates = true };

        public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
        {
            Attempts++;
            return Task.FromResult(answer());
        }
    }

    private sealed class ThrowingClient(Func<Exception> createFailure) : IHonuaFeatureEditClient
    {
        public string ProviderName => FeatureProtocolIds.OgcFeatures;

        public FeatureEditCapabilities EditCapabilities { get; } = new() { SupportsUpdates = true };

        public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
            => throw createFailure();
    }

    private sealed class OneFailingCollectionClient(string collectionId, Exception error, Action? beforeFailure = null)
        : IHonuaFeatureQueryClient
    {
        public string ProviderName => FeatureProtocolIds.OgcFeatures;

        public Task<FeatureQueryResult> QueryAsync(FeatureQueryRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public async IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
            FeatureQueryRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            if (request.Source.CollectionId == collectionId)
            {
                beforeFailure?.Invoke();
                throw error;
            }

            yield return new FeatureQueryResult { Features = [CreateFeature("1")], NumberReturned = 1 };
        }
    }
}
