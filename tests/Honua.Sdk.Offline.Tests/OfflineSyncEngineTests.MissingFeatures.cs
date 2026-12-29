// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    private const int GeneralFailureCode = 1000;

    public static TheoryData<FeatureEditError> AnswersToTheDeleteOfAMissingFeature() =>
    [
        new FeatureEditError { Code = 404, Message = "Feature 42 not found" },
        new FeatureEditError { Code = 1003, Message = "Feature 42 not found" },
        new FeatureEditError { Code = GeneralFailureCode, Message = "Feature 42 not found" },
        new FeatureEditError { CommitUnknown = true, Message = "The server did not confirm the requested delete." },
    ];

    [Theory]
    [MemberData(nameof(AnswersToTheDeleteOfAMissingFeature), DisableDiscoveryEnumeration = true)]
    public async Task PushAsync_DeleteOfAFeatureThatIsAlreadyGone_IsDone(FeatureEditError answer)
    {
        var journal = new ClaimingChangeJournal([CreateOperation(OfflineEditOperationKind.Delete)]);

        var result = await CreateEngine(new FakeQueryClient(), RefusingClient(answer), new FakeOfflineStore(), journal).PushAsync(PackageId);

        Assert.Equal((ClaimingChangeJournal.Status.Uploaded, 1, 0), (journal.StatusOf("op-1"), result.Succeeded, result.Failures.Count));
    }

    [Fact]
    public async Task PushAsync_RequestToDeleteAMissingFeatureIsRefused_IsDone()
    {
        var journal = new ClaimingChangeJournal([CreateOperation(OfflineEditOperationKind.Delete)]);
        var client = new FakeEditClient { ApplyError = HttpFailure(HttpStatusCode.NotFound) };

        await CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal).PushAsync(PackageId);

        Assert.Equal(ClaimingChangeJournal.Status.Uploaded, journal.StatusOf("op-1"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PushAsync_RefusedDeleteOfAFeatureThatMayExist_IsKeptAsFailed(bool canBeRead)
    {
        var journal = new ClaimingChangeJournal([CreateOperation(OfflineEditOperationKind.Delete)]);
        var query = canBeRead ? new FakeQueryClient() : new FakeQueryClient { PagesError = HttpFailure(HttpStatusCode.NotFound) };
        if (canBeRead)
        {
            query.Pages.Enqueue(new FeatureQueryResult { Features = [Row(BaseRow)] });
        }

        await CreateEngine(
            query, RefusingClient(new FeatureEditError { Code = 404, Message = "Not found" }), new FakeOfflineStore(), journal).PushAsync(PackageId);

        Assert.Equal(ClaimingChangeJournal.Status.Failed, journal.StatusOf("op-1"));
    }

    [Theory]
    [InlineData(403)]
    [InlineData(423)]
    [InlineData(1005)]
    [InlineData(1007)]
    public async Task PushAsync_DeleteOfAProtectedFeatureThatTheUserCannotSee_IsKept(int code)
    {
        var journal = new ClaimingChangeJournal([CreateOperation(OfflineEditOperationKind.Delete)]);
        var client = RefusingClient(new FeatureEditError { Code = code, Message = "Not allowed" });

        var result = await CreateEngine(new FakeQueryClient(), client, new FakeOfflineStore(), journal).PushAsync(PackageId);

        Assert.Equal(0, result.Succeeded);
        Assert.NotEqual(ClaimingChangeJournal.Status.Uploaded, journal.StatusOf("op-1"));
    }

    [Theory]
    [InlineData(OfflineConflictStrategy.ClientWins)]
    [InlineData(OfflineConflictStrategy.ServerWins)]
    public async Task PushAsync_ServerReportsTheMissingFeatureOfAnUpdateWithAGeneralCode_KeepsItForReview(OfflineConflictStrategy strategy)
    {
        var journal = new ClaimingChangeJournal([CreateEditOfBase(OfflineEditOperationKind.Update, """{"status":"closed"}""")]);
        var query = new VanishingFeatureClient(readsBeforeItVanishes: strategy == OfflineConflictStrategy.ClientWins ? 0 : 1);

        await CreateEngine(
            query, RefusingClient(new FeatureEditError { Code = GeneralFailureCode, Message = "Feature 42 not found" }),
            new FakeOfflineStore(), journal, options: new() { ConflictStrategy = strategy }).PushAsync(PackageId);

        Assert.Equal(ClaimingChangeJournal.Status.Conflict, journal.StatusOf("op-1"));
    }

    private static AnsweringClient RefusingClient(FeatureEditError error) => new(request => new FeatureEditResponse
    {
        UpdateResults = [.. request.Updates.Select(_ => new FeatureEditResult { Error = error })],
        DeleteResults = [.. request.DeleteObjectIds.Select(_ => new FeatureEditResult { Error = error }), .. request.DeleteIds.Select(_ => new FeatureEditResult { Error = error })],
    });

    private sealed class VanishingFeatureClient(int readsBeforeItVanishes) : IHonuaFeatureQueryClient
    {
        private int _reads;

        public string ProviderName => FeatureProtocolIds.OgcFeatures;

        public Task<FeatureQueryResult> QueryAsync(FeatureQueryRequest request, CancellationToken cancellationToken = default)
            => throw new NotSupportedException("The engine reads pages.");

        public async IAsyncEnumerable<FeatureQueryResult> QueryPagesAsync(
            FeatureQueryRequest request,
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            await Task.Yield();
            yield return new FeatureQueryResult { Features = _reads++ < readsBeforeItVanishes ? [Row(BaseRow)] : [] };
        }
    }
}
