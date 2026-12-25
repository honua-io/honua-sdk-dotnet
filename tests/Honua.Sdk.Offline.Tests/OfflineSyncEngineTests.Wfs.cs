// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Offline.Abstractions;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.Testing;

namespace Honua.Sdk.Offline.Tests;

public sealed partial class OfflineSyncEngineTests
{
    private const string UnknownInsert = """
        <OperationResults>
          <OperationResult action="Insert" handle="add-0" committed="unknown">
            <Error>Commit acknowledgement lost</Error>
          </OperationResult>
        </OperationResults>
        """;

    private const string DuplicateReceipts = """
        <TransactionSummary><totalInserted>1</totalInserted></TransactionSummary>
        <OperationResults>
          <OperationResult action="Insert" handle="add-0" committed="true"/>
          <OperationResult action="Insert" handle="add-0" committed="false"/>
        </OperationResults>
        """;

    [Theory]
    [InlineData(UnknownInsert, OfflineConflictStrategy.ManualReview)]
    [InlineData(UnknownInsert, OfflineConflictStrategy.ServerWins)]
    [InlineData(UnknownInsert, OfflineConflictStrategy.ClientWins)]
    [InlineData(DuplicateReceipts, OfflineConflictStrategy.ClientWins)]
    [InlineData("<TransactionSummary/>", OfflineConflictStrategy.ServerWins)]
    [InlineData("<TransactionSummary><totalInserted>bad</totalInserted></TransactionSummary>", OfflineConflictStrategy.ClientWins)]
    [InlineData("<TransactionSummary><totalInserted>2</totalInserted></TransactionSummary>", OfflineConflictStrategy.ManualReview)]
    public async Task PushAsync_WfsUnconfirmedInsert_RequiresManualReview(string body, OfflineConflictStrategy strategy)
    {
        var posts = 0;
        using var http = CreateWfsHttpClient(_ =>
        {
            posts++;
            return WfsResponse(body);
        });
        var journal = new RecordingUploadJournal(WfsOperation(OfflineEditOperationKind.Add));
        var engine = CreateEngine(new FakeQueryClient(), new HonuaWfsClient(http), new FakeOfflineStore(), journal,
            options: new OfflineSyncEngineOptions { ConflictStrategy = strategy });

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.Conflicts);
        var conflict = Assert.Single(journal.Conflicts);
        Assert.True(conflict.Error?.CommitUnknown);
        if (body == UnknownInsert)
        {
            Assert.Equal("Commit acknowledgement lost", conflict.Error?.Message);
        }

        Assert.Empty(journal.Failed);
        Assert.Empty(journal.RetryCheckpoints);
        Assert.Empty(journal.Uploads);
        Assert.Empty(journal.Succeeded);
        Assert.Equal(0, (await engine.PushAsync("field-area-1")).Loaded);
        Assert.Equal(1, posts);
    }

    [Theory]
    [InlineData(OfflineEditOperationKind.Update, "<TransactionSummary/>")]
    [InlineData(OfflineEditOperationKind.Delete, "<TransactionSummary/>")]
    [InlineData(OfflineEditOperationKind.Delete, """
        <OperationResults>
          <OperationResult action="Delete" handle="delete-0" committed="true"><ResourceId rid="parks.99"/></OperationResult>
        </OperationResults>
        """)]
    public async Task PushAsync_WfsUnconfirmedTarget_Retries(OfflineEditOperationKind kind, string body)
    {
        using var http = CreateWfsHttpClient(_ => WfsResponse(body));
        var journal = new RecordingUploadJournal(WfsOperation(kind));
        var engine = CreateEngine(new FakeQueryClient(), new HonuaWfsClient(http), new FakeOfflineStore(), journal);

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.RetryableFailures);
        Assert.Equal(1, Assert.Single(journal.RetryCheckpoints).AttemptCount);
        Assert.Empty(journal.Failed);
        Assert.Empty(journal.Uploads);
    }

    [Fact]
    public async Task PushAsync_WfsExceptionReportWithoutAnErrorStatus_CountsAsAnAnswer()
    {
        using var http = CreateWfsHttpClient(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""
                <ows:ExceptionReport xmlns:ows="http://www.opengis.net/ows/1.1" version="2.0.0">
                  <ows:Exception exceptionCode="InvalidParameterValue"><ows:ExceptionText>Unknown property</ows:ExceptionText></ows:Exception>
                </ows:ExceptionReport>
                """, Encoding.UTF8, "application/xml"),
        });
        var journal = new RecordingUploadJournal(WfsOperation(OfflineEditOperationKind.Update));
        var engine = CreateEngine(new FakeQueryClient(), new HonuaWfsClient(http), new FakeOfflineStore(), journal);

        await engine.PushAsync("field-area-1");

        Assert.Equal(1, Assert.Single(journal.RetryCheckpoints).AttemptCount);
    }

    [Theory]
    [InlineData(OfflineEditOperationKind.Add, """
        <OperationResults><OperationResult action="Insert" committed="true" handle="add-0"/></OperationResults>
        """)]
    [InlineData(OfflineEditOperationKind.Add, """
        <InsertResults><Feature handle="add-0"><ResourceId rid="parks.42"/></Feature></InsertResults>
        """)]
    [InlineData(OfflineEditOperationKind.Update, "<TransactionSummary><totalUpdated>1</totalUpdated></TransactionSummary>")]
    [InlineData(OfflineEditOperationKind.Delete, "<TransactionSummary><totalDeleted>1</totalDeleted></TransactionSummary>")]
    public async Task PushAsync_WfsMatchingCommitEvidence_RecordsUpload(OfflineEditOperationKind kind, string body)
    {
        using var http = CreateWfsHttpClient(_ => WfsResponse(body));
        var journal = new RecordingUploadJournal(WfsOperation(kind));
        var engine = CreateEngine(new FakeQueryClient(), new HonuaWfsClient(http), new FakeOfflineStore(), journal);

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.Succeeded);
        var upload = Assert.Single(journal.Uploads);
        if (kind == OfflineEditOperationKind.Delete)
        {
            var delete = Assert.Single(upload.Response.DeleteResults);
            Assert.Equal(42, delete.ObjectId);
            Assert.Equal("42", delete.Id);
        }
    }

    [Fact]
    public async Task PushAsync_WfsDeleteByResourceId_RecordsUpload()
    {
        using var http = CreateWfsHttpClient(_ => WfsResponse("<TransactionSummary><totalDeleted>1</totalDeleted></TransactionSummary>"));
        var delete = WfsOperation(OfflineEditOperationKind.Delete) with { DeleteObjectIds = [], DeleteIds = ["parks.42"] };
        var journal = new RecordingUploadJournal(delete);
        var engine = CreateEngine(new FakeQueryClient(), new HonuaWfsClient(http), new FakeOfflineStore(), journal);

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.Succeeded);
        Assert.Equal(42, Assert.Single(Assert.Single(journal.Uploads).Response.DeleteResults).ObjectId);
    }

    [Fact]
    public async Task PushAsync_WfsDeleteOfNumericAndNamedResourceIds_RecordsUpload()
    {
        using var http = CreateWfsHttpClient(_ => WfsResponse("<TransactionSummary><totalDeleted>2</totalDeleted></TransactionSummary>"));
        var delete = WfsOperation(OfflineEditOperationKind.Delete) with
        {
            DeleteObjectIds = [],
            DeleteIds = ["parks.42", "parks.north-8"],
        };
        var journal = new RecordingUploadJournal(delete);
        var engine = CreateEngine(new FakeQueryClient(), new HonuaWfsClient(http), new FakeOfflineStore(), journal);

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.Succeeded);
    }

    [Fact]
    public async Task PushAsync_HttpConflictOnUpdate_RecordsConflictAndUploadsNextAdd()
    {
        var posts = 0;
        using var http = CreateWfsHttpClient(_ => ++posts == 1
            ? new HttpResponseMessage(HttpStatusCode.Conflict) { Content = new StringContent("version changed") }
            : WfsResponse("<TransactionSummary><totalInserted>1</totalInserted></TransactionSummary>"));
        var journal = new FakeChangeJournal([
            WfsOperation(OfflineEditOperationKind.Update),
            CreateOperationOnOtherFeature(OfflineEditOperationKind.Add) with { Source = new FeatureSource { TypeName = "parks" } },
        ]);
        var engine = CreateEngine(new FakeQueryClient(), new HonuaWfsClient(http), new FakeOfflineStore(), journal,
            options: new OfflineSyncEngineOptions { ConflictStrategy = OfflineConflictStrategy.ManualReview });

        var result = await engine.PushAsync("field-area-1");

        Assert.Equal(1, result.Conflicts);
        Assert.Equal(1, result.Succeeded);
        var conflict = Assert.Single(journal.Conflicts);
        Assert.Equal("op-1", conflict.OperationId);
        Assert.Equal(409, conflict.Error?.Code);
        Assert.Equal(["op-2"], journal.Succeeded);
        Assert.Empty(journal.RetryCheckpoints);
        Assert.Equal(2, posts);
    }

    private static OfflineChangeJournalEntry WfsOperation(OfflineEditOperationKind kind)
        => CreateOperation(kind) with { Source = new FeatureSource { TypeName = "parks" } };

    private static HttpClient CreateWfsHttpClient(Func<HttpRequestMessage, HttpResponseMessage> respond)
        => new(new MockHttpHandler(request => Task.FromResult(respond(request)))) { BaseAddress = new Uri("https://example.test") };

    private static HttpResponseMessage WfsResponse(string body) => new(HttpStatusCode.OK)
    {
        Content = new StringContent($"<TransactionResponse>{body}</TransactionResponse>", Encoding.UTF8, "application/xml"),
    };
}
