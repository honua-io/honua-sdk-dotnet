// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.OData.Models;

namespace Honua.Sdk.OgcFeatures.Tests.OData;

public sealed class ODataLongFilterTests
{
    private const string Page = """{"@odata.count":3,"value":[{"ObjectId":7}]}""";
    private static readonly string LongFilter = $"ObjectId in ({string.Join(',', Enumerable.Range(1, 5000))})";
    private static readonly ODataQueryOptions LongQuery = new() { Filter = LongFilter };

    [Fact]
    public async Task QueryEntitiesAsync_LongFilter_IsSentInTheBodyOfABatch()
    {
        var sent = new List<SentRequest>();

        var page = await ReadAsync(client => client.QueryEntitiesAsync("Features", LongQuery), Answer(200, Page), sent);

        Assert.Equal(7, Assert.Single(page.Entities).GetProperty("ObjectId").GetInt32());
        var request = Assert.Single(sent);
        Assert.Equal((HttpMethod.Post, "/gis/odata/$batch"), (request.Method, request.PathAndQuery));
        var operation = Assert.Single(request.Operations);
        Assert.Equal("GET", operation.GetProperty("method").GetString());
        Assert.Equal($"Features?$filter={Uri.EscapeDataString(LongFilter)}", operation.GetProperty("url").GetString());
        Assert.Equal("application/json", operation.GetProperty("headers").GetProperty("Accept").GetString());
    }

    [Fact]
    public async Task QueryEntitiesAsync_ShortFilter_IsSentInTheAddress()
    {
        var sent = new List<SentRequest>();

        await ReadAsync(client => client.QueryEntitiesAsync("Features", new ODataQueryOptions { Filter = "ObjectId eq 7" }), Page, sent);

        Assert.Equal((HttpMethod.Get, "/gis/odata/Features?$filter=ObjectId%20eq%207"), (sent.Single().Method, sent.Single().PathAndQuery));
    }

    [Fact]
    public async Task QueryPagesAsync_LongNextLink_IsSentInABatchToo()
    {
        var sent = new List<SentRequest>();
        var next = $"https://honua.test/gis/odata/Features?$filter={Uri.EscapeDataString(LongFilter)}&$skiptoken=2";
        var replies = new Queue<string>([Answer(200, $$"""{"value":[{"ObjectId":1}],"@odata.nextLink":"{{next}}"}"""), Answer(200, Page)]);

        var pageCount = await ReadAsync(
            client => client.QueryPagesAsync("Features", LongQuery).CountAsync().AsTask(), replies.Dequeue, sent);

        Assert.Equal(2, pageCount);
        Assert.EndsWith("&$skiptoken=2", sent[1].Operations.Single().GetProperty("url").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetCountAsync_LongFilter_ReadsTheCountOfAnEmptyPage()
    {
        var sent = new List<SentRequest>();

        Assert.Equal(3, await ReadAsync(client => client.GetCountAsync("Features", LongQuery), Answer(200, Page), sent));

        var url = sent.Single().Operations.Single().GetProperty("url").GetString();
        Assert.EndsWith("&$top=0&$count=true", url, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetDeltaAsync_LongFilter_KeepsThePreferenceHeader()
    {
        var sent = new List<SentRequest>();

        await ReadAsync(client => client.GetDeltaAsync("Features", LongQuery), Answer(200, Page), sent);

        var headers = sent.Single().Operations.Single().GetProperty("headers");
        Assert.Equal("odata.track-changes", headers.GetProperty("Prefer").GetString());
    }

    [Theory]
    [InlineData(400, "The filter is wrong.")]
    [InlineData(503, "Try again later.")]
    public async Task RefusedReadInABatch_ThrowsTheErrorOfTheRead(int status, string message)
    {
        var error = await Assert.ThrowsAsync<HonuaODataException>(() => ReadAsync(
            client => client.QueryEntitiesAsync("Features", LongQuery),
            Answer(status, $$"""{"error":{"code":"Refused","message":"{{message}}"} }"""),
            []));

        Assert.Equal((HttpStatusCode)status, error.StatusCode);
        Assert.Equal("Refused", error.ErrorCode);
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
        Assert.False(error.WriteMayHaveCommitted);
    }

    [Theory]
    [InlineData("""{"responses":[]}""")]
    [InlineData("""{"responses":[{"id":"other","status":200,"body":{"value":[]}}]}""")]
    [InlineData("""{"responses":[{"id":"1","status":0}]}""")]
    public async Task BatchWithoutTheAnswer_Throws(string reply)
    {
        await Assert.ThrowsAsync<HonuaODataException>(
            () => ReadAsync(client => client.QueryEntitiesAsync("Features", LongQuery), reply, []));
    }

    private static string Answer(int status, string body) => $$"""{"responses":[{"id":"1","status":{{status}},"body":{{body}} }]}""";

    private static Task<T> ReadAsync<T>(Func<HonuaODataClient, Task<T>> read, string reply, List<SentRequest> sent)
        => ReadAsync(read, () => reply, sent);

    private static async Task<T> ReadAsync<T>(Func<HonuaODataClient, Task<T>> read, Func<string> nextReply, List<SentRequest> sent)
    {
        using var handler = new MockHttpHandler(async request =>
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync();
            sent.Add(new SentRequest(request.Method, request.RequestUri!.PathAndQuery, body));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(nextReply(), Encoding.UTF8, "application/json"),
            };
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test/gis") };
        return await read(new HonuaODataClient(http));
    }

    private sealed record SentRequest(HttpMethod Method, string PathAndQuery, string Body)
    {
        public JsonElement[] Operations => JsonElement.Parse(Body).GetProperty("requests").EnumerateArray().ToArray();
    }
}
