// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Catalogs.Records.Models;
using Honua.Sdk.Catalogs.RecordsTests.Fixtures;

namespace Honua.Sdk.Catalogs.RecordsTests;

public sealed class RecordsReadTests
{
    public static TheoryData<IReadOnlyList<double>> UnusableBoxes => [[], [-158, 21, -157], [-158, 21, double.NaN, 22]];

    [Theory]
    [MemberData(nameof(UnusableBoxes))]
    public async Task UnusableBox_IsRefusedBeforeARequestIsSent(IReadOnlyList<double> bbox)
    {
        var client = TestHelpers.CreateOgcRecordsClient(_ => throw new InvalidOperationException("A request was sent."));

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetRecordsAsync("datasets", new OgcRecordsQuery { Bbox = bbox }));
    }

    [Fact]
    public async Task ListCollections_ReadsEveryPage()
    {
        var client = TestHelpers.CreateOgcRecordsClient(request => Task.FromResult(TestHelpers.CreateRawJsonResponse(
            request.RequestUri!.Query.Contains("page=2", StringComparison.Ordinal)
                ? """{"collections":[{"id":"b"}]}"""
                : """{"collections":[{"id":"a"}],"links":[{"rel":"next","href":"/ogc/records/collections?f=json&page=2"}]}""")));

        Assert.Equal(["a", "b"], (await client.ListCollectionsAsync()).Select(collection => collection.Id));
    }

    [Theory]
    [InlineData("""{"error":{"code":"503","message":"The catalog is locked."}}""")]
    [InlineData("""{"title":"Unavailable","status":503,"detail":"The catalog is locked."}""")]
    public async Task ErrorSentWithASuccessStatus_IsRaisedByEveryRead(string body)
    {
        var client = TestHelpers.CreateOgcRecordsClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(body)));
        Func<Task>[] reads =
        [
            () => client.ListCollectionsAsync(),
            () => client.GetRecordsAsync("datasets"),
            () => client.GetRecordsPagesAsync("datasets").ToListAsync().AsTask(),
        ];

        foreach (var read in reads)
        {
            var failure = await Assert.ThrowsAsync<HonuaHttpException>(read);
            Assert.Equal(("The catalog is locked.", HonuaFailureKind.Unavailable, HttpStatusCode.OK), (failure.Message, failure.FailureKind, failure.StatusCode));
        }
    }
}
