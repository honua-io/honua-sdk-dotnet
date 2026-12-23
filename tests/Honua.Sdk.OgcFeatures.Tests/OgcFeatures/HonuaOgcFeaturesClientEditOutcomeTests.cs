// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Models;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;
using Polly.Timeout;

namespace Honua.Sdk.OgcFeatures.Tests.OgcFeatures;

public sealed class HonuaOgcFeaturesClientEditOutcomeTests
{
    private const string Collection = "buildings";

    public static TheoryData<Exception> LostReplies => new()
    {
        new HttpRequestException(HttpRequestError.ResponseEnded, "reset", new IOException("reset", new SocketException())),
        ConnectionFailed(mayHaveCommitted: true),
        new IOException("reset"),
        new TimeoutRejectedException("timed out"),
        new TaskCanceledException("timed out", new TimeoutException()),
    };

    [Theory]
    [MemberData(nameof(LostReplies))]
    public async Task ThirdOfFiveEditsResets_ReportsTwoDoneOneUnknownAndTwoNotSent(Exception lostReply)
    {
        var requests = 0;
        var client = EditClient(_ => ++requests == 3 ? throw lostReply : TestHelpers.CreateNoContentResponse());

        var response = await client.ApplyEditsAsync(new FeatureEditRequest
        {
            Source = Source,
            RollbackOnFailure = false,
            Updates = [Update(1), Update(2)],
            DeleteObjectIds = [3, 4, 5],
        });

        Assert.Equal(3, requests);
        Assert.False(response.Succeeded);
        Assert.Equal(
            [FeatureEditOutcome.Succeeded, FeatureEditOutcome.Succeeded],
            response.UpdateResults.Select(result => result.Outcome));
        Assert.Equal(
            [("3", FeatureEditOutcome.Unknown), ("4", FeatureEditOutcome.NotSent), ("5", FeatureEditOutcome.NotSent)],
            response.DeleteResults.Select(result => (result.Id, result.Outcome)));
    }

    [Fact]
    public async Task LostReplyToAnAdd_LeavesTheUpdatesAndDeletesNotSent()
    {
        var response = await EditClient(_ => throw new IOException("reset")).ApplyEditsAsync(new FeatureEditRequest
        {
            Source = Source,
            RollbackOnFailure = false,
            Adds = [new FeatureEditFeature { Id = "draft" }],
            Updates = [Update(2)],
            DeleteIds = ["c"],
        });

        Assert.Equal(FeatureEditOutcome.Unknown, Assert.Single(response.AddResults).Outcome);
        var update = Assert.Single(response.UpdateResults);
        Assert.Equal((2, FeatureEditOutcome.NotSent), (update.ObjectId, update.Outcome));
        Assert.Equal(FeatureEditOutcome.NotSent, Assert.Single(response.DeleteResults).Outcome);
    }

    public static TheoryData<Exception> UnsentRequests => [ConnectionRefused, ConnectionFailed(mayHaveCommitted: false)];

    [Theory]
    [MemberData(nameof(UnsentRequests))]
    public async Task ConnectionRefusedPartWay_ReportsThatEditAsNotSent(Exception refused)
    {
        var requests = 0;
        var client = EditClient(_ => ++requests == 2 ? throw refused : TestHelpers.CreateNoContentResponse());

        var response = await client.ApplyEditsAsync(new FeatureEditRequest { Source = Source, RollbackOnFailure = false, DeleteIds = ["a", "b"] });

        Assert.Equal(
            [FeatureEditOutcome.Succeeded, FeatureEditOutcome.NotSent],
            response.DeleteResults.Select(result => result.Outcome));
    }

    [Fact]
    public async Task UnexpectedErrorPartWay_KeepsTheResultsAlreadyCollected()
    {
        var requests = 0;
        var client = EditClient(_ => ++requests == 2 ? throw new InvalidOperationException("handler") : TestHelpers.CreateNoContentResponse());

        var response = await client.ApplyEditsAsync(new FeatureEditRequest { Source = Source, RollbackOnFailure = false, DeleteIds = ["a", "b", "c"] });

        Assert.Equal(
            [FeatureEditOutcome.Succeeded, FeatureEditOutcome.Unknown, FeatureEditOutcome.NotSent],
            response.DeleteResults.Select(result => result.Outcome));
    }

    [Fact]
    public async Task ConnectionRefusedForTheFirstEdit_Throws()
        => await Assert.ThrowsAsync<HttpRequestException>(() => EditClient(_ => throw ConnectionRefused).ApplyEditsAsync(
            new FeatureEditRequest { Source = Source, RollbackOnFailure = false, DeleteIds = ["a", "b"] }));

    [Fact]
    public async Task CallerCancelsWhileTheThirdOfFiveEditsIsSent_ThrowsWithTheOutcomeOfEachEdit()
    {
        using var cancellation = new CancellationTokenSource();
        var requests = 0;
        var client = EditClient(_ =>
        {
            if (++requests == 3)
            {
                cancellation.Cancel();
                throw new TaskCanceledException("canceled", null, cancellation.Token);
            }

            return TestHelpers.CreateNoContentResponse();
        });

        var canceled = await Assert.ThrowsAsync<FeatureEditCanceledException>(() => client.ApplyEditsAsync(
            new FeatureEditRequest { Source = Source, RollbackOnFailure = false, Updates = [Update(1), Update(2)], DeleteObjectIds = [3, 4, 5] },
            cancellation.Token));

        Assert.Equal(3, requests);
        Assert.Equal(cancellation.Token, canceled.CancellationToken);
        Assert.Equal(
            [FeatureEditOutcome.Succeeded, FeatureEditOutcome.Succeeded],
            canceled.Response.UpdateResults.Select(result => result.Outcome));
        Assert.Equal(
            [("3", FeatureEditOutcome.Unknown), ("4", FeatureEditOutcome.NotSent), ("5", FeatureEditOutcome.NotSent)],
            canceled.Response.DeleteResults.Select(result => (result.Id, result.Outcome)));
    }

    [Fact]
    public async Task CallerCancelsBetweenEdits_TheAnsweredEditKeepsItsResult()
    {
        using var cancellation = new CancellationTokenSource();
        var client = EditClient(_ => new CancelsOnceReadResponse(cancellation));

        var canceled = await Assert.ThrowsAsync<FeatureEditCanceledException>(() => client.ApplyEditsAsync(
            new FeatureEditRequest { Source = Source, RollbackOnFailure = false, DeleteIds = ["a", "b"] }, cancellation.Token));

        Assert.Equal(
            [FeatureEditOutcome.Succeeded, FeatureEditOutcome.NotSent],
            canceled.Response.DeleteResults.Select(result => result.Outcome));
    }

    [Fact]
    public async Task CallerCancelsAfterTheLastEditWasAnswered_ReturnsTheResults()
    {
        using var cancellation = new CancellationTokenSource();
        var client = EditClient(_ => new CancelsOnceReadResponse(cancellation));

        var response = await client.ApplyEditsAsync(new FeatureEditRequest { Source = Source, DeleteIds = ["a"] }, cancellation.Token);

        Assert.True(response.Succeeded);
    }

    [Fact]
    public async Task ErrorThatIsNoCancellation_IsNotHiddenByOne()
    {
        using var cancellation = new CancellationTokenSource();
        var client = EditClient(_ =>
        {
            cancellation.Cancel();
            throw new InvalidOperationException("The handler is broken.");
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => client.ApplyEditsAsync(
            new FeatureEditRequest { Source = Source, DeleteIds = ["a"] }, cancellation.Token));
    }

    [Fact]
    public async Task ErrorThatIsNoCancellation_AfterAnAnsweredEdit_IsReportedInTheResults()
    {
        using var cancellation = new CancellationTokenSource();
        var requests = 0;
        var client = EditClient(_ =>
        {
            if (++requests == 1)
            {
                return TestHelpers.CreateNoContentResponse();
            }

            cancellation.Cancel();
            throw new InvalidOperationException("The handler is broken.");
        });

        var response = await client.ApplyEditsAsync(
            new FeatureEditRequest { Source = Source, RollbackOnFailure = false, DeleteIds = ["a", "b", "c"] }, cancellation.Token);

        Assert.Equal(
            [FeatureEditOutcome.Succeeded, FeatureEditOutcome.Unknown, FeatureEditOutcome.NotSent],
            response.DeleteResults.Select(result => result.Outcome));
        Assert.Contains("The handler is broken.", response.DeleteResults[1].Error?.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CallerCancelsBeforeTheFirstEdit_NothingIsSent()
    {
        var client = EditClient(_ => throw new InvalidOperationException("Unexpected request."));

        var canceled = await Assert.ThrowsAsync<FeatureEditCanceledException>(() => client.ApplyEditsAsync(
            new FeatureEditRequest { Source = Source, DeleteIds = ["a"] }, new CancellationToken(canceled: true)));

        Assert.Equal(FeatureEditOutcome.NotSent, Assert.Single(canceled.Response.DeleteResults).Outcome);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, FeatureEditOutcome.Unknown)]
    [InlineData(HttpStatusCode.GatewayTimeout, FeatureEditOutcome.Unknown)]
    [InlineData(HttpStatusCode.Conflict, FeatureEditOutcome.Rejected)]
    [InlineData(HttpStatusCode.ServiceUnavailable, FeatureEditOutcome.Rejected)]
    public async Task ErrorStatus_IsReportedForThatEditAndTheNextOneIsSent(HttpStatusCode status, FeatureEditOutcome outcome)
    {
        var requests = 0;
        var client = EditClient(_ => new HttpResponseMessage(++requests == 1 ? status : HttpStatusCode.NoContent));

        var response = await client.ApplyEditsAsync(new FeatureEditRequest { Source = Source, RollbackOnFailure = false, DeleteIds = ["a", "b"] });

        Assert.Equal([outcome, FeatureEditOutcome.Succeeded], response.DeleteResults.Select(result => result.Outcome));
        Assert.Equal((int)status, response.DeleteResults[0].Error?.Code);
    }

    [Theory]
    [InlineData("https://honua.test/ogc/features/collections/buildings/items/42", "42")]
    [InlineData("/ogc/features/collections/buildings/items/a%2F7?f=json", "a/7")]
    [InlineData("items/42/", "42")]
    public async Task CreateAnsweredWithOnlyALocation_ReturnsItsId(string location, string expectedId)
    {
        var client = TestHelpers.CreateOgcFeaturesClient(_ => Task.FromResult(CreatedAt(location)));

        var created = await client.CreateItemAsync(Collection, new OgcFeature { Id = JsonElement.Parse("\"draft\"") });
        var response = await ((IHonuaFeatureEditClient)client).ApplyEditsAsync(AddDraft);

        Assert.Equal(expectedId, created.Id?.GetString());
        var result = Assert.Single(response.AddResults);
        Assert.Equal((expectedId, FeatureEditOutcome.Succeeded), (result.Id, result.Outcome));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("/ogc/features/collections/buildings/items")]
    [InlineData("/ogc/features/collections/buildings")]
    [InlineData("https://honua.test/")]
    public async Task CreateAnsweredWithoutAnId_IsUnknownInsteadOfEchoingTheCallersId(string? location)
    {
        var client = TestHelpers.CreateOgcFeaturesClient(_ => Task.FromResult(CreatedAt(location)));

        var created = await client.CreateItemAsync(Collection, new OgcFeature { Id = JsonElement.Parse("\"draft\"") });
        var response = await ((IHonuaFeatureEditClient)client).ApplyEditsAsync(AddDraft);

        Assert.Null(created.Id);
        var result = Assert.Single(response.AddResults);
        Assert.Equal((null, FeatureEditOutcome.Unknown), (result.Id, result.Outcome));
    }

    [Theory]
    [InlineData("\"\"", null, FeatureEditOutcome.Unknown)]
    [InlineData("{}", null, FeatureEditOutcome.Unknown)]
    [InlineData("true", "items/42", FeatureEditOutcome.Succeeded)]
    public async Task CreateAnsweredWithAnUnusableId_TakesTheIdFromTheLocation(string id, string? location, FeatureEditOutcome outcome)
    {
        var client = EditClient(_ =>
        {
            var answer = CreatedAt(location);
            answer.Content = new StringContent($$$"""{"type":"Feature","id":{{{id}}},"geometry":null,"properties":{}}""");
            return answer;
        });

        var result = Assert.Single((await client.ApplyEditsAsync(AddDraft)).AddResults);

        Assert.Equal((location is null ? null : "42", outcome), (result.Id, result.Outcome));
    }

    [Fact]
    public async Task CreateAnsweredWithMalformedJson_IsUnknown()
    {
        var client = EditClient(_ => TestHelpers.CreateRawJsonResponse("{", HttpStatusCode.Created));

        var response = await client.ApplyEditsAsync(AddDraft);

        Assert.Equal(FeatureEditOutcome.Unknown, Assert.Single(response.AddResults).Outcome);
    }

    private static FeatureSource Source => new() { CollectionId = Collection };

    private static FeatureEditRequest AddDraft => new() { Source = Source, Adds = [new FeatureEditFeature { Id = "draft" }] };

    private static HttpRequestException ConnectionRefused => new(HttpRequestError.ConnectionError, "refused");

    private static HonuaHttpException ConnectionFailed(bool mayHaveCommitted) => new("The connection failed.", new HonuaHttpFailure
    {
        Receipt = HonuaFailureReceiptFactory.FromClientFailure(HonuaFailureKind.Transport) with { WriteMayHaveCommitted = mayHaveCommitted },
    });

    private static FeatureEditFeature Update(long objectId) => new()
    {
        ObjectId = objectId,
        Attributes = new Dictionary<string, JsonElement> { ["status"] = JsonElement.Parse("\"closed\"") },
    };

    private static HttpResponseMessage CreatedAt(string? location)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Created);
        if (location is not null)
        {
            response.Headers.TryAddWithoutValidation("Location", location);
        }

        return response;
    }

    private static IHonuaFeatureEditClient EditClient(Func<HttpRequestMessage, HttpResponseMessage> respond)
        => TestHelpers.CreateOgcFeaturesClient(request => Task.FromResult(respond(request)));

    private sealed class CancelsOnceReadResponse(CancellationTokenSource cancellation) : HttpResponseMessage(HttpStatusCode.NoContent)
    {
        protected override void Dispose(bool disposing)
        {
            cancellation.Cancel();
            base.Dispose(disposing);
        }
    }
}
