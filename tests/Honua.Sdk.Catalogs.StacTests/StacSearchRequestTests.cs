// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Catalogs.Stac;
using Honua.Sdk.Catalogs.Stac.Models;
using Honua.Sdk.Catalogs.StacTests.Fixtures;

namespace Honua.Sdk.Catalogs.StacTests;

public sealed class StacSearchRequestTests
{
    private const string NoItems = """{"type":"FeatureCollection","features":[]}""";

    public static TheoryData<IReadOnlyList<double>> UnusableBoxes => [[], [-158, 21, -157], [-158, 21, -157, 22, 0], [-158, 21, double.NaN, 22], [-158, 22, -157, 21]];

    [Theory]
    [MemberData(nameof(UnusableBoxes))]
    public async Task UnusableBox_IsRefusedBeforeARequestIsSent(IReadOnlyList<double> bbox)
    {
        var client = TestHelpers.CreateStacClient(_ => throw new InvalidOperationException("A request was sent."));

        await Assert.ThrowsAsync<ArgumentException>(() => client.SearchAsync(new StacSearchQuery { Bbox = bbox }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.PostSearchAsync(new StacSearchRequest { Bbox = bbox }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetItemsAsync("imagery", new StacItemsQuery { Bbox = bbox }));
    }

    [Fact]
    public async Task NextLinkThatDoesNotAskForAMerge_ReplacesTheRequestBody()
    {
        var bodies = new List<string>();
        var client = TestHelpers.CreateStacClient(async request =>
        {
            bodies.Add(await request.Content!.ReadAsStringAsync());
            return TestHelpers.CreateRawJsonResponse(bodies.Count > 1 ? NoItems : """
                {"type":"FeatureCollection","features":[{"type":"Feature","id":"1"}],
                 "links":[{"rel":"next","href":"https://honua.example.test/stac/search","method":"POST","body":{"collections":["imagery"],"token":"t2"}}]}
                """);
        });

        await client.PostSearchPagesAsync(new StacSearchRequest { Collections = ["imagery"], Offset = 50 }).ToListAsync();

        Assert.Equal("""{"collections":["imagery"],"token":"t2"}""", bodies[1]);
    }

    [Fact]
    public async Task ListCollections_ReadsEveryPage()
    {
        var client = TestHelpers.CreateStacClient(request => Task.FromResult(TestHelpers.CreateRawJsonResponse(
            request.RequestUri!.Query.Contains("page=2", StringComparison.Ordinal)
                ? """{"collections":[{"id":"b"}]}"""
                : """{"collections":[{"id":"a"}],"links":[{"rel":"next","href":"/stac/collections?page=2"}]}""")));

        Assert.Equal(["a", "b"], (await client.ListCollectionsAsync()).Select(collection => collection.Id));
    }

    [Theory]
    [InlineData("""{"error":{"code":"503","message":"The catalog is locked."}}""")]
    [InlineData("""{"title":"Unavailable","status":503,"detail":"The catalog is locked."}""")]
    public async Task ErrorSentWithASuccessStatus_IsRaisedByEveryRead(string body)
    {
        var client = TestHelpers.CreateStacClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(body)));
        Func<Task>[] reads =
        [
            () => client.ListCollectionsAsync(),
            () => client.GetItemsAsync("imagery"),
            () => client.SearchAsync(),
            () => client.SearchPagesAsync().ToListAsync().AsTask(),
        ];

        foreach (var read in reads)
        {
            var failure = await Assert.ThrowsAsync<HonuaHttpException>(read);
            Assert.Equal(("The catalog is locked.", HonuaFailureKind.Unavailable, HttpStatusCode.OK), (failure.Message, failure.FailureKind, failure.StatusCode));
        }
    }

    [Fact]
    public async Task AnswerWithoutItsList_IsNotAnEmptyResult()
    {
        var client = TestHelpers.CreateStacClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse("""{"message":"try later"}""")));

        Assert.Equal(HonuaFailureKind.InvalidResponse, (await Assert.ThrowsAsync<HonuaHttpException>(() => client.SearchAsync())).FailureKind);
        Assert.Equal(HonuaFailureKind.InvalidResponse, (await Assert.ThrowsAsync<HonuaHttpException>(() => client.ListCollectionsAsync())).FailureKind);
    }

    [Fact]
    public async Task IdWithAComma_IsSearchedAsOneId()
    {
        string? body = null;
        var client = TestHelpers.CreateStacClient(async request =>
        {
            body = request.Content is null ? null : await request.Content.ReadAsStringAsync();
            return TestHelpers.CreateRawJsonResponse(NoItems);
        });

        await client.SearchAsync(new StacSearchQuery { Ids = ["scene 7,8"] });

        Assert.Equal("""{"ids":["scene 7,8"]}""", body);
    }

    [Fact]
    public async Task ItemIdWithAComma_IsRefusedWhereItCannotBeSent()
    {
        var client = TestHelpers.CreateStacClient(_ => throw new InvalidOperationException("A request was sent."));

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetItemsAsync("imagery", new StacItemsQuery { Ids = ["scene 7,8"] }));
    }
}
