// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    private const string BaseRow = """{"name":"Ala Moana","status":"open"}""";

    public static TheoryData<OfflineEditOperationKind, string, string> ServerChangesThatConflict() => new()
    {
        { OfflineEditOperationKind.Update, """{"status":"closed"}""", """{"name":"Ala Moana","status":"planned"}""" },
        { OfflineEditOperationKind.Update, """{"status":null}""", """{"name":"Ala Moana","status":"planned"}""" },
        { OfflineEditOperationKind.Update, """{"status":"closed"}""", """{"name":"Ala Moana","status":null}""" },
        { OfflineEditOperationKind.Update, """{"name":"Magic Island","status":"closed"}""", """{"name":"Ala Moana","status":"planned"}""" },
        { OfflineEditOperationKind.Delete, "{}", """{"name":"Ala Moana","status":"planned"}""" },
    };

    [Theory]
    [MemberData(nameof(ServerChangesThatConflict))]
    public async Task PushAsync_ServerChangedTheEditedValues_RecordsBothSidesAndSendsNothing(
        OfflineEditOperationKind kind, string edited, string current)
    {
        var (journal, edits) = await PushAgainstAsync(CreateEditOfBase(kind, edited), Row(current));

        var conflict = Assert.Single(journal.Conflicts);
        Assert.NotNull(conflict.ServerFeature);
        Assert.True(JsonElement.DeepEquals(Row(current).Attributes["status"], conflict.ServerFeature.Attributes["status"]));
        Assert.Equal(kind, conflict.LocalOperation.OperationKind);
        Assert.Contains("status", conflict.Reason, StringComparison.Ordinal);
        Assert.Empty(edits.Requests);
    }

    public static TheoryData<OfflineEditOperationKind, string, string> ServerRowsThatAllowTheEdit() => new()
    {
        { OfflineEditOperationKind.Update, """{"status":"closed"}""", BaseRow },
        { OfflineEditOperationKind.Update, """{"status":"closed"}""", """{"name":"Renamed","status":"open"}""" },
        { OfflineEditOperationKind.Update, """{"status":"closed"}""", """{"name":"Ala Moana","status":"closed"}""" },
        { OfflineEditOperationKind.Delete, "{}", BaseRow },
    };

    [Theory]
    [MemberData(nameof(ServerRowsThatAllowTheEdit))]
    public async Task PushAsync_ServerKeptTheEditedValues_SendsTheEdit(
        OfflineEditOperationKind kind, string edited, string current)
    {
        var (journal, edits) = await PushAgainstAsync(CreateEditOfBase(kind, edited), Row(current));

        Assert.Empty(journal.Conflicts);
        Assert.Single(edits.Requests);
    }

    [Theory]
    [InlineData("""{"x":3,"y":4}""", 1)]
    [InlineData("""{"x":1,"y":2}""", 0)]
    [InlineData("""{"x":5,"y":6,"spatialReference":{"wkid":4326}}""", 0)]
    [InlineData("""{"x":5,"y":6,"z":7}""", 1)]
    public async Task PushAsync_EditedGeometry_ConflictsOnlyWhenTheServerMovedTheFeature(string current, int conflicts)
    {
        var edit = CreateEditOfBase(OfflineEditOperationKind.Update, "{}");
        edit = edit with
        {
            Feature = edit.Feature! with { Geometry = Json("""{"x":5,"y":6}""") },
            BaseFeatures = [Row(BaseRow) with { Geometry = Json("""{"x":1,"y":2}""") }],
        };

        var (journal, _) = await PushAgainstAsync(edit, Row(BaseRow) with { Geometry = Json(current) });

        Assert.Equal(conflicts, journal.Conflicts.Count);
    }

    [Fact]
    public async Task PushAsync_ServerAddedAPropertyToAnEditedObjectValue_RecordsAConflict()
    {
        var edit = CreateEditOfBase(OfflineEditOperationKind.Update, """{"details":{"a":2}}""") with
        {
            BaseFeatures = [Row("""{"details":{"a":1}}""")],
        };

        var (journal, edits) = await PushAgainstAsync(edit, Row("""{"details":{"a":2,"b":99}}"""));

        Assert.Single(journal.Conflicts);
        Assert.Empty(edits.Requests);
    }

    [Theory]
    [InlineData("open")]
    [InlineData("earlier edit")]
    public async Task PushAsync_ServerHasTheVersionBeforeOrAfterAnEarlierEdit_SendsTheNextEdit(string status)
    {
        var edit = CreateEditOfBase(OfflineEditOperationKind.Update, """{"status":"closed"}""") with
        {
            BaseFeatures = [Row(BaseRow), Row("""{"name":"Ala Moana","status":"earlier edit"}""")],
        };

        var (journal, edits) = await PushAgainstAsync(edit, Row($$"""{"name":"Ala Moana","status":"{{status}}"}"""));

        Assert.Empty(journal.Conflicts);
        Assert.Single(edits.Requests);
    }

    [Fact]
    public async Task PushAsync_ServerChangedAFeatureAddedEarlierInTheRun_RecordsAConflict()
    {
        var add = CreateOperation(OfflineEditOperationKind.Add) with
        {
            Feature = new FeatureEditFeature { Id = "local-1", Attributes = Row(BaseRow).Attributes },
        };
        var update = CreateEditOfBase(OfflineEditOperationKind.Update, """{"status":"closed"}""") with { OperationId = "op-2" };
        update = update with
        {
            Feature = update.Feature! with { ObjectId = null, Id = "local-1" },
            BaseFeatures = [Row(BaseRow) with { Id = "local-1" }],
        };
        var journal = new FakeChangeJournal([add, update]);
        var edits = new FakeEditClient();
        edits.Responses.Enqueue(new FeatureEditResponse { AddResults = [new FeatureEditResult { Succeeded = true, ObjectId = 42 }] });
        var query = new FakeQueryClient();
        query.Pages.Enqueue(new FeatureQueryResult { Features = [Row("""{"name":"Ala Moana","status":"planned"}""")] });

        await CreateEngine(query, edits, new FakeOfflineStore(), journal).PushAsync(PackageId);

        Assert.Equal("op-2", Assert.Single(journal.Conflicts).OperationId);
    }

    [Fact]
    public async Task PushAsync_ClientWins_SendsTheEditOverTheServerChange()
    {
        var (journal, edits) = await PushAgainstAsync(
            CreateEditOfBase(OfflineEditOperationKind.Update, """{"status":"closed"}"""),
            Row("""{"status":"planned"}"""),
            OfflineConflictStrategy.ClientWins);

        Assert.Empty(journal.Conflicts);
        Assert.Single(edits.Requests);
    }

    [Fact]
    public async Task PushAsync_ServerWins_DropsTheEditWhenTheServerChanged()
    {
        var (journal, edits) = await PushAgainstAsync(
            CreateEditOfBase(OfflineEditOperationKind.Update, """{"status":"closed"}"""),
            Row("""{"status":"planned"}"""),
            OfflineConflictStrategy.ServerWins);

        Assert.Equal(["op-1"], journal.Succeeded);
        Assert.Empty(edits.Requests);
    }

    [Theory]
    [InlineData(OfflineConflictStrategy.ManualReview, 0, 1)]
    [InlineData(OfflineConflictStrategy.ServerWins, 0, 0)]
    [InlineData(OfflineConflictStrategy.ClientWins, 1, 0)]
    public async Task PushAsync_ServerDeletedTheEditedFeature_FollowsTheStrategy(OfflineConflictStrategy strategy, int requests, int conflicts)
    {
        var (journal, edits) = await PushAgainstAsync(
            CreateEditOfBase(OfflineEditOperationKind.Update, """{"status":"closed"}"""), current: null, strategy);

        Assert.Equal((requests, conflicts), (edits.Requests.Count, journal.Conflicts.Count));
        Assert.All(journal.Conflicts, conflict => Assert.Contains("deleted", conflict.Reason, StringComparison.Ordinal));
    }

    [Fact]
    public async Task PushAsync_DeleteOfAFeatureThatIsGone_IsSent()
    {
        var (journal, edits) = await PushAgainstAsync(CreateEditOfBase(OfflineEditOperationKind.Delete, "{}"), current: null);

        Assert.Empty(journal.Conflicts);
        Assert.Single(edits.Requests);
    }

    [Theory]
    [InlineData(OfflineConflictStrategy.ManualReview, true)]
    [InlineData(OfflineConflictStrategy.ServerWins, true)]
    [InlineData(OfflineConflictStrategy.ClientWins, true)]
    [InlineData(OfflineConflictStrategy.ServerWins, false)]
    public async Task PushAsync_UpdateOfAFeatureWhoseAddFailed_IsKeptWithTheAdd(OfflineConflictStrategy strategy, bool hasBase)
    {
        var add = CreateOperation(OfflineEditOperationKind.Add) with
        {
            OperationId = "op-add",
            Feature = new FeatureEditFeature { ObjectId = -1, Attributes = Row(BaseRow).Attributes },
        };
        var update = CreateEditOfBase(OfflineEditOperationKind.Update, """{"status":"closed"}""") with
        {
            OperationId = "op-update",
            BaseFeatures = hasBase ? [Row(BaseRow) with { Id = "-1" }] : [],
        };
        update = update with { Feature = update.Feature! with { ObjectId = -1 } };
        var journal = new ClaimingChangeJournal([add, update]);
        var server = new AnsweringClient(request => request.Adds.Count > 0
            ? new FeatureEditResponse { AddResults = [new() { Error = new FeatureEditError { Code = 400, Message = "Invalid status" } }] }
            : new FeatureEditResponse { UpdateResults = [new() { Error = new FeatureEditError { Code = 1002, Message = "Feature not found" } }] });
        var query = new FakeQueryClient();
        query.Pages.Enqueue(new FeatureQueryResult());

        await CreateEngine(query, server, new FakeOfflineStore(), journal, options: new() { ConflictStrategy = strategy }).PushAsync(PackageId);

        Assert.Equal(
            (ClaimingChangeJournal.Status.Failed, ClaimingChangeJournal.Status.Failed),
            (journal.StatusOf("op-add"), journal.StatusOf("op-update")));
    }

    [Theory]
    [InlineData(404, OfflineConflictStrategy.ManualReview)]
    [InlineData(1002, OfflineConflictStrategy.ManualReview)]
    [InlineData(1002, OfflineConflictStrategy.ServerWins)]
    [InlineData(1002, OfflineConflictStrategy.ClientWins)]
    public async Task PushAsync_ServerAnswersThatTheFeatureIsGone_KeepsTheEditForReview(int code, OfflineConflictStrategy strategy)
    {
        var journal = new ClaimingChangeJournal([CreateEditOfBase(OfflineEditOperationKind.Update, """{"status":"closed"}""")]);

        await PushToServerWithoutTheFeatureAsync(journal, code, strategy);

        Assert.Equal(ClaimingChangeJournal.Status.Conflict, journal.StatusOf("op-1"));
    }

    [Theory]
    [InlineData(404, OfflineConflictStrategy.ManualReview)]
    [InlineData(1002, OfflineConflictStrategy.ServerWins)]
    [InlineData(1002, OfflineConflictStrategy.ClientWins)]
    public async Task PushAsync_ServerNeverHadTheFeatureAsFarAsKnown_KeepsTheEditAsFailed(int code, OfflineConflictStrategy strategy)
    {
        var journal = new ClaimingChangeJournal([CreateOperation(OfflineEditOperationKind.Update)]);

        await PushToServerWithoutTheFeatureAsync(journal, code, strategy);

        Assert.Equal(ClaimingChangeJournal.Status.Failed, journal.StatusOf("op-1"));
    }

    // The feature is deleted after the engine has compared it and before the edit arrives.
    private static Task<OfflinePushResult> PushToServerWithoutTheFeatureAsync(
        ClaimingChangeJournal journal, int code, OfflineConflictStrategy strategy)
    {
        var edits = new AnsweringClient(_ => new FeatureEditResponse
        {
            UpdateResults = [new() { Error = new FeatureEditError { Code = code, Message = "Feature not found" } }],
        });
        var query = new FakeQueryClient();
        query.Pages.Enqueue(new FeatureQueryResult { Features = [Row(BaseRow)] });
        return CreateEngine(query, edits, new FakeOfflineStore(), journal, options: new() { ConflictStrategy = strategy }).PushAsync(PackageId);
    }

    [Fact]
    public async Task PushAsync_ServerRowCannotBeRead_KeepsTheEditQueued()
    {
        var journal = new FakeChangeJournal([CreateEditOfBase(OfflineEditOperationKind.Update, """{"status":"closed"}""")]);
        var edits = new FakeEditClient();
        var query = new FakeQueryClient { PagesError = HttpFailure(HttpStatusCode.ServiceUnavailable) };

        await CreateEngine(query, edits, new FakeOfflineStore(), journal).PushAsync(PackageId);

        Assert.Single(journal.RetryCheckpoints);
        Assert.Empty(edits.Requests);
    }

    [Theory]
    [InlineData(new long[] { 42 }, false)]
    [InlineData(new long[] { 42, 43 }, true)]
    public async Task PushAsync_DeleteOfAFeatureWithoutBase_IsLogged(long[] deleted, bool isLogged)
    {
        var logger = new FakeLogger<OfflineSyncEngine>();
        var query = new FakeQueryClient();
        query.Pages.Enqueue(new FeatureQueryResult { Features = [Row(BaseRow)] });
        var delete = CreateEditOfBase(OfflineEditOperationKind.Delete, "{}") with { DeleteIds = [], DeleteObjectIds = deleted };

        await CreateEngine(query, CreateAcceptingClient(), new FakeOfflineStore(), new FakeChangeJournal([delete]), logger: logger)
            .PushAsync(PackageId);

        Assert.Equal(isLogged, logger.Entries.Any(entry => entry.Message.Contains("without a check", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task PushAsync_EditWithoutBase_IsSentUncheckedAndLogged()
    {
        var logger = new FakeLogger<OfflineSyncEngine>();
        var query = new FakeQueryClient();
        var edits = CreateAcceptingClient();
        var journal = new FakeChangeJournal([CreateOperation(OfflineEditOperationKind.Update)]);

        await CreateEngine(query, edits, new FakeOfflineStore(), journal, logger: logger).PushAsync(PackageId);

        Assert.Single(edits.Requests);
        Assert.Empty(query.Requests);
        Assert.Contains(logger.Entries, entry => entry.Message.Contains("without a check", StringComparison.Ordinal));
    }

    private static async Task<(FakeChangeJournal Journal, FakeEditClient Edits)> PushAgainstAsync(
        OfflineChangeJournalEntry edit,
        FeatureRecord? current,
        OfflineConflictStrategy strategy = OfflineConflictStrategy.ManualReview)
    {
        var journal = new FakeChangeJournal([edit]);
        var edits = CreateAcceptingClient();
        var query = new FakeQueryClient();
        query.Pages.Enqueue(new FeatureQueryResult { Features = current is null ? [] : [current] });
        var options = new OfflineSyncEngineOptions { ConflictStrategy = strategy };
        await CreateEngine(query, edits, new FakeOfflineStore(), journal, options: options).PushAsync(PackageId);
        return (journal, edits);
    }

    private static FakeEditClient CreateAcceptingClient()
    {
        FeatureEditResult[] accepted = [new() { Succeeded = true, ObjectId = 42 }];
        return new AnsweringClient(request => new FeatureEditResponse
        {
            UpdateResults = request.Updates.Count > 0 ? accepted : [],
            DeleteResults = request.DeleteObjectIds.Count > 0 ? accepted : [],
        });
    }

    private static OfflineChangeJournalEntry CreateEditOfBase(OfflineEditOperationKind kind, string edited)
        => CreateOperation(kind) with
        {
            Feature = kind == OfflineEditOperationKind.Update
                ? new FeatureEditFeature { ObjectId = 42, Attributes = Row(edited).Attributes }
                : null,
            BaseFeatures = [Row(BaseRow)],
        };

    private static FeatureRecord Row(string attributes)
        => new() { Id = "42", Attributes = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(attributes)! };

    private static JsonElement Json(string text) => JsonSerializer.Deserialize<JsonElement>(text);

    private sealed class AnsweringClient(Func<FeatureEditRequest, FeatureEditResponse> answer)
        : FakeEditClient, IHonuaFeatureEditClient
    {
        Task<FeatureEditResponse> IHonuaFeatureEditClient.ApplyEditsAsync(
            FeatureEditRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(answer(request));
        }
    }
}
