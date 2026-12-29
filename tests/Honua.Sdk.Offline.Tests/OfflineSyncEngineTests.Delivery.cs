// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.Testing;
using Xunit;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    private const int MoreEditsThanAnOutageStops = 60;

    [Fact]
    public async Task PushAsync_OneLayerIsOutOfReach_SendsTheEditsOfTheOtherLayers()
    {
        var closed = Enumerable.Range(1, MoreEditsThanAnOutageStops)
            .Select(id => UpdateName($"closed-{id}", id, "local") with { SourceId = "closed" });
        var journal = new ClaimingChangeJournal([.. closed, UpdateName("open", 900, "local")]);
        var server = new RecordingFeatureServer();
        foreach (var id in Enumerable.Range(1, MoreEditsThanAnOutageStops))
        {
            server.FailOnce($"closed-{id}", new HttpRequestException("Unavailable", null, HttpStatusCode.ServiceUnavailable));
        }

        var result = await PushAsync(server, journal, batchSize: 40);

        Assert.Equal(ClaimingChangeJournal.Status.Uploaded, journal.StatusOf("open"));
        Assert.Equal((50, MoreEditsThanAnOutageStops), (result.RetryableFailures, result.PendingChangeCount));
    }

    [Fact]
    public async Task PushAsync_ManyEditsThatNeverGetAnAnswer_DoNotKeepTheOthersFromBeingSent()
    {
        const int silent = 120;
        var journal = new ClaimingChangeJournal(
            Enumerable.Range(1, silent + 30).Select(id => UpdateName($"op-{id}", id, "local")));
        var server = new RecordingFeatureServer();

        for (var push = 0; push < 5; push++)
        {
            foreach (var id in Enumerable.Range(1, silent))
            {
                server.FailOnce($"op-{id}", new TimeoutException("No answer."));
            }

            await PushAsync(server, journal, batchSize: 40);
            journal.ReleaseHeldEdits();
        }

        Assert.All(Enumerable.Range(silent + 1, 30), id =>
            Assert.Equal(ClaimingChangeJournal.Status.Uploaded, journal.StatusOf($"op-{id}")));
    }

    [Fact]
    public async Task PushAsync_EditThatOnceGotNoAnswer_IsSentAlthoughManyOthersNeverGetOne()
    {
        var journal = new ClaimingChangeJournal(
            Enumerable.Range(1, MoreEditsThanAnOutageStops + 1).Select(id => UpdateName($"op-{id}", id, "local")));
        var server = new RecordingFeatureServer();
        var recovered = $"op-{MoreEditsThanAnOutageStops + 1}";
        server.FailOnce(recovered, new TimeoutException("No answer."));

        for (var push = 0; push < 4; push++)
        {
            foreach (var id in Enumerable.Range(1, MoreEditsThanAnOutageStops))
            {
                server.FailOnce($"op-{id}", new TimeoutException("No answer."));
            }

            await PushAsync(server, journal);
            journal.ReleaseHeldEdits();
        }

        Assert.Equal(ClaimingChangeJournal.Status.Uploaded, journal.StatusOf(recovered));
    }

    [Fact]
    public async Task PushAsync_AnotherRunClaimsAPostponedEdit_LeavesItsClaim()
    {
        var journal = new ClaimingChangeJournal([
            UpdateName("op-a", 42, "first") with { Delivery = new OfflineEditDelivery { LastUnansweredUtc = DateTimeOffset.UnixEpoch } },
        ]);
        journal.AfterRelease = () => journal.GetPendingAsync(PackageId, 1);

        await PushAsync(new RecordingFeatureServer(), journal);

        Assert.Equal(ClaimingChangeJournal.Status.Claimed, journal.StatusOf("op-a"));
    }

    [Fact]
    public async Task PushAsync_EditThatGotNoAnswer_IsStillSentBeforeLaterEditsOfItsFeature()
    {
        var journal = new ClaimingChangeJournal(
            [UpdateName("op-a", 42, "first"), UpdateName("op-b", 42, "second"), UpdateName("op-c", 43, "other")]);
        var server = new RecordingFeatureServer();
        server.FailOnce("op-a", new TimeoutException("No answer."));
        await PushAsync(server, journal);
        journal.ReleaseHeldEdits();

        var result = await PushAsync(server, journal);

        Assert.Equal((2, 0), (result.Succeeded, result.PendingChangeCount));
        Assert.Equal("second", server.Names["42"]);
    }

    [Fact]
    public async Task PushAsync_UnexpectedClientFailure_HoldsThatEditAndSendsTheOthers()
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first"), UpdateName("op-b", 43, "second")]);
        var server = new RecordingFeatureServer();
        server.FailOnce("op-a", new InvalidOperationException("The token store is locked."));

        var result = await PushAsync(server, journal);

        Assert.Contains("The token store is locked.", Assert.Single(result.Failures).Reason);
        Assert.Equal(ClaimingChangeJournal.Status.Held, journal.StatusOf("op-a"));
        Assert.Equal(1, Assert.Single(await journal.GetUnsentAsync(PackageId)).AttemptCount);
        Assert.Equal(ClaimingChangeJournal.Status.Uploaded, journal.StatusOf("op-b"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PushAsync_ManyFeaturesWithoutPermission_SendsTheEditsBehindThem(bool clientThrows)
    {
        var journal = new ClaimingChangeJournal(
            Enumerable.Range(1, MoreEditsThanAnOutageStops + 1).Select(id => UpdateName($"op-{id}", id, "local")));
        var server = new RecordingFeatureServer();
        foreach (var id in Enumerable.Range(1, MoreEditsThanAnOutageStops))
        {
            if (clientThrows)
            {
                server.FailOnce($"op-{id}", new ProtocolCodeException(protocolCode: 0, httpStatus: 403));
            }
            else
            {
                server.Reject($"op-{id}", new FeatureEditError { Code = 403, Message = "Not your feature" });
            }
        }

        await PushAsync(server, journal);

        Assert.Equal(ClaimingChangeJournal.Status.Uploaded, journal.StatusOf($"op-{MoreEditsThanAnOutageStops + 1}"));
    }

    [Theory]
    [InlineData(1006)]
    [InlineData(1005)]
    [InlineData(503)]
    [InlineData(409)]
    [InlineData(1004)]
    [InlineData(1000)]
    public async Task PushAsync_ServerRepeatsARefusalToItsKey_SendsTheEditAgainWithANewKey(int code)
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first")]);
        var server = new RepeatingFeatureServer { NextAnswer = new FeatureEditError { Code = code, Message = "refused" } };
        await PushAsync(server, journal);
        server.NextAnswer = null;

        await SendAgainAsync(journal);
        await PushAsync(server, journal);

        Assert.Equal(ClaimingChangeJournal.Status.Uploaded, journal.StatusOf("op-a"));
        Assert.Equal(2, server.Keys.Distinct().Count());
    }

    [Theory]
    [InlineData(1009, OfflineEditOperationKind.Update)]
    [InlineData(1009, OfflineEditOperationKind.Add)]
    [InlineData(500, OfflineEditOperationKind.Add)]
    public async Task PushAsync_ServerDoesNotSayThatItLeftTheEditOut_KeepsItsKey(int code, OfflineEditOperationKind kind)
    {
        var journal = new ClaimingChangeJournal([CreateOperation(kind)]);
        var server = new RepeatingFeatureServer { NextAnswer = new FeatureEditError { Code = code } };

        await PushAsync(server, journal);
        await SendAgainAsync(journal);
        await PushAsync(server, journal);

        Assert.Equal(2, server.Keys.Count);
        Assert.Single(server.Keys.Distinct());
    }

    [Fact]
    public async Task RetryFailed_ServerRepeatsAnUnclearRefusalOfAnAdd_SendsItWithANewKey()
    {
        var journal = new ClaimingChangeJournal([CreateOperation(OfflineEditOperationKind.Add)]);
        var server = new RepeatingFeatureServer { NextAnswer = new FeatureEditError { Code = 1000, Message = "refused" } };
        await PushAsync(server, journal);
        Assert.Equal(ClaimingChangeJournal.Status.Failed, journal.StatusOf("op-1"));
        server.NextAnswer = null;

        await SendAgainAsync(journal);
        await PushAsync(server, journal);

        Assert.Equal(ClaimingChangeJournal.Status.Uploaded, journal.StatusOf("op-1"));
        Assert.Equal([server.Keys[0], server.Keys[0], server.Keys[2]], server.Keys);
        Assert.NotEqual(server.Keys[0], server.Keys[2]);
    }

    [Fact]
    public async Task PushAsync_ServerCannotBeReachedForDays_KeepsTheKeyedAddOutOfReview()
    {
        var journal = new ClaimingChangeJournal([CreateOperation(OfflineEditOperationKind.Add)]);
        var clock = new SettableClock();
        var server = new UnreachableServer();
        var engine = CreateEngine(
            new FakeQueryClient(), server, new FakeOfflineStore(), journal, options: new OfflineSyncEngineOptions { Clock = clock });

        for (var day = 0; day < 3; day++)
        {
            await engine.PushAsync(PackageId);
            journal.ReleaseHeldEdits();
            clock.Now += TimeSpan.FromDays(1);
        }

        await engine.PushAsync(PackageId);

        Assert.Equal((ClaimingChangeJournal.Status.Held, 4), (journal.StatusOf("op-1"), server.Attempts));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PushAsync_ServerAbortsBecauseAnEarlierSendMayStillRun_UsesUpNoAttempt(bool mayHaveCommitted)
    {
        var journal = new ClaimingChangeJournal([UpdateName("op-a", 42, "first")]);

        await PushAsync(new FailingKeyedClient(new AbortedException(mayHaveCommitted)), journal);

        Assert.Equal(ClaimingChangeJournal.Status.Held, journal.StatusOf("op-a"));
        Assert.Equal(0, Assert.Single(await journal.GetUnsentAsync(PackageId)).AttemptCount);
    }

    [Fact]
    public async Task PushAsync_UnconfirmedAddIsOlderThanItsKey_GoesToReviewUntilTheApplicationSendsItAgain()
    {
        var journal = new ClaimingChangeJournal([CreateOperation(OfflineEditOperationKind.Add)]);
        var server = new RepeatingFeatureServer { NextAnswer = new FeatureEditError { CommitUnknown = true, Unanswered = true } };
        var clock = new SettableClock();
        var engine = CreateEngine(
            new FakeQueryClient(), server, new FakeOfflineStore(), journal, options: new OfflineSyncEngineOptions { Clock = clock });

        await engine.PushAsync(PackageId);
        clock.Now += TimeSpan.FromHours(23);
        await SendAgainAsync(journal);
        await engine.PushAsync(PackageId);
        Assert.Equal(ClaimingChangeJournal.Status.Held, journal.StatusOf("op-1"));

        clock.Now += TimeSpan.FromHours(1);
        await SendAgainAsync(journal);
        await engine.PushAsync(PackageId);
        Assert.Equal((ClaimingChangeJournal.Status.Conflict, 2), (journal.StatusOf("op-1"), server.Keys.Count));

        await SendAgainAsync(journal);
        await engine.PushAsync(PackageId);
        Assert.Equal(3, server.Keys.Count);
    }

    [Fact]
    public async Task PushAsync_CallerCancelsWhileAnAddIsOnItsWay_RemembersWhenItWasSent()
    {
        var journal = new ClaimingChangeJournal([CreateOperation(OfflineEditOperationKind.Add)]);
        using var cancellation = new CancellationTokenSource();
        var server = new RepeatingFeatureServer { BeforeAnswer = cancellation.Cancel };
        var clock = new SettableClock();
        var engine = CreateEngine(
            new FakeQueryClient(), server, new FakeOfflineStore(), journal, options: new OfflineSyncEngineOptions { Clock = clock });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.PushAsync(PackageId, cancellation.Token));

        var edit = Assert.Single(await journal.GetUnsentAsync(PackageId));
        Assert.Equal((ClaimingChangeJournal.Status.Pending, clock.Now), (journal.StatusOf("op-1"), edit.Delivery.UnconfirmedSinceUtc));
    }

    [Theory]
    [InlineData(408, true)]
    [InlineData(500, true)]
    [InlineData(502, true)]
    [InlineData(507, true)]
    [InlineData(524, true)]
    [InlineData(429, false)]
    [InlineData(503, false)]
    public async Task PushAsync_OgcAddAnsweredWithAnErrorStatus_GoesToReviewWhenItMayBeStored(int status, bool needsReview)
    {
        using var http = new HttpClient(new MockHttpHandler(_ => Task.FromResult(new HttpResponseMessage((HttpStatusCode)status))))
        {
            BaseAddress = new Uri("https://example.test"),
        };
        var journal = new ClaimingChangeJournal([CreateOperation(OfflineEditOperationKind.Add)]);

        await PushAsync(new HonuaOgcFeaturesClient(http), journal);

        Assert.Equal(needsReview ? ClaimingChangeJournal.Status.Conflict : ClaimingChangeJournal.Status.Held, journal.StatusOf("op-1"));
    }

    private static async Task SendAgainAsync(ClaimingChangeJournal journal)
    {
        foreach (var edit in await journal.GetUnsentAsync(PackageId))
        {
            await journal.MarkPendingAsync(edit.OperationId);
        }

        foreach (var failed in await journal.GetFailedAsync(PackageId))
        {
            await journal.RetryFailedAsync(failed.Edit.OperationId);
        }
    }

#pragma warning disable CA1032 // Only the failure kind and the write outcome matter to these tests.
    private sealed class AbortedException(bool mayHaveCommitted) : HonuaException("A previous attempt with this idempotency key may have committed.")
#pragma warning restore CA1032
    {
        public override HonuaFailureReceipt FailureReceipt { get; } = new()
        {
            Kind = HonuaFailureKind.Conflict,
            ProtocolCode = "10",
            WriteMayHaveCommitted = mayHaveCommitted,
        };
    }

    private sealed class UnreachableServer : IHonuaIdempotentFeatureEditClient
    {
        public int Attempts { get; private set; }

        public string ProviderName => FeatureProtocolIds.OgcFeatures;

        public FeatureEditCapabilities EditCapabilities { get; } = new() { SupportsAdds = true };

        public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("The engine must send every edit with a key.");

        public Task<FeatureEditResponse> ApplyIdempotentEditsAsync(
            FeatureEditRequest request, string idempotencyKey, CancellationToken cancellationToken = default)
        {
            Attempts++;
            throw new HttpRequestException(HttpRequestError.ConnectionError, "The server is out of reach.");
        }
    }

    private sealed class SettableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>A server that gives the same key the same answer.</summary>
    private sealed class RepeatingFeatureServer : IHonuaIdempotentFeatureEditClient
    {
        private readonly Dictionary<string, FeatureEditError?> _answers = [];

        public FeatureEditError? NextAnswer { get; set; }

        public Action? BeforeAnswer { get; init; }

        public List<string> Keys { get; } = [];

        public string ProviderName => FeatureProtocolIds.OgcFeatures;

        public FeatureEditCapabilities EditCapabilities { get; } = new() { SupportsAdds = true, SupportsUpdates = true };

        public Task<FeatureEditResponse> ApplyEditsAsync(FeatureEditRequest request, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("The engine must send every edit with a key.");

        public Task<FeatureEditResponse> ApplyIdempotentEditsAsync(
            FeatureEditRequest request, string idempotencyKey, CancellationToken cancellationToken = default)
        {
            Keys.Add(idempotencyKey);
            BeforeAnswer?.Invoke();
            cancellationToken.ThrowIfCancellationRequested();
            _answers.TryAdd(idempotencyKey, NextAnswer);
            var error = _answers[idempotencyKey];
            return Task.FromResult(new FeatureEditResponse
            {
                AddResults = [.. request.Adds.Select(ResultOf)],
                UpdateResults = [.. request.Updates.Select(ResultOf)],
            });

            FeatureEditResult ResultOf(FeatureEditFeature feature)
                => new() { ObjectId = feature.ObjectId, Succeeded = error is null, Error = error };
        }
    }
}
