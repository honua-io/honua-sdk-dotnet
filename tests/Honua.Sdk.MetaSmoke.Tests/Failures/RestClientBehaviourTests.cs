// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.Streaming;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

/// <summary>Answers every client must handle alike, on the registered pipeline and on an application's own HttpClient.</summary>
public sealed class RestClientBehaviourTests
{
    private const string SignInPage = "<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Sign in</title></head></html>";

    private static readonly TimeSpan ShortTimeout = TimeSpan.FromMilliseconds(100);

    private static readonly ServerReply NoAnswer = async (_, token) =>
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, token);
        return new HttpResponseMessage(HttpStatusCode.OK);
    };

    public static TheoryData<string, bool> Reads => WithBothHttpClients(RestClientCalls.Reads.Keys);

    public static TheoryData<string, bool> Writes => WithBothHttpClients(RestClientCalls.Writes.Keys);

    public static TheoryData<string, bool> Documents => WithBothHttpClients(
        [.. RestClientCalls.Json.Keys, .. RestClientCalls.GeoServices.Keys, .. RestClientCalls.Ows.Keys]);

    public static TheoryData<string, bool> JsonDocuments =>
        WithBothHttpClients([.. RestClientCalls.Json.Keys, .. RestClientCalls.GeoServices.Keys]);

    public static TheoryData<string> BoundedDocuments =>
        ["Catalog", "Coverages", "Geocoding", "Processes", "Records", "Scenes", "Spec", "Stac", "Wfs"];

    [Fact]
    public async Task EveryRegisteredClient_HasARow()
    {
        using var host = new RestClientHost(Reply(HttpStatusCode.Forbidden, "{}", "application/json"));
        foreach (var call in RestClientCalls.Reads.Values.Concat(RestClientCalls.Writes.Values).Concat(GrpcClientCalls.Reads.Values))
        {
            await Assert.ThrowsAnyAsync<HonuaException>(() => call(host));
        }

        Type[] webSocketClients = [typeof(HonuaFeatureStreamClient)];
        Assert.Equal(webSocketClients, host.RegisteredClients.Except(host.UsedClients));
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task ReadBelowAPathPrefix_KeepsThePrefix(string client, bool applicationHttpClient) =>
        await AssertKeepsThePrefixAsync(RestClientCalls.Reads[client], applicationHttpClient);

    [Theory]
    [MemberData(nameof(Writes))]
    public async Task WriteBelowAPathPrefix_KeepsThePrefix(string client, bool applicationHttpClient) =>
        await AssertKeepsThePrefixAsync(RestClientCalls.Writes[client], applicationHttpClient);

    [Theory]
    [MemberData(nameof(Documents))]
    public async Task WebPageInsteadOfADocument_IsAnInvalidResponse(string client, bool applicationHttpClient)
    {
        var failure = await FailureOf(client, Reply(HttpStatusCode.OK, SignInPage, "text/html"), applicationHttpClient);

        AssertFailure(failure, HonuaFailureKind.InvalidResponse, status: null);
    }

    [Theory]
    [MemberData(nameof(Documents))]
    public async Task TruncatedDocument_IsAnInvalidResponse(string client, bool applicationHttpClient)
    {
        var body = RestClientCalls.Ows.ContainsKey(client) ? "<Capabilities><Service>" : "{\"id\":";

        var failure = await FailureOf(client, Reply(HttpStatusCode.OK, body, "application/octet-stream"), applicationHttpClient);

        AssertFailure(failure, HonuaFailureKind.InvalidResponse, status: null);
    }

    [Theory]
    [MemberData(nameof(JsonDocuments))]
    public async Task EmptyObject_IsReadOrIsAnInvalidResponse(string client, bool applicationHttpClient)
    {
        using var host = CreateHost(Reply(HttpStatusCode.OK, "{}", "application/json"), applicationHttpClient);

        if (await Record.ExceptionAsync(() => RestClientCalls.Reads[client](host)) is { } failure)
        {
            AssertFailure(Assert.IsAssignableFrom<HonuaException>(failure), HonuaFailureKind.InvalidResponse, status: null);
        }
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task ProblemDocument_GivesTheStatusTheReasonAndTheKind(string client, bool applicationHttpClient)
    {
        foreach (var (status, kind) in ProblemKinds)
        {
            var problem = $$"""{"type":"about:blank","title":"Refused","status":{{status}},"detail":"Reason {{status}}."}""";

            var failure = await FailureOf(
                client, Reply((HttpStatusCode)status, problem, "application/problem+json"), applicationHttpClient);

            if (client == "Zarr" && status == 404)
            {
                // A store answers 404 for each metadata file it does not have, so no single answer is the reason.
                AssertFailure(failure, kind, status: null);
                continue;
            }

            AssertFailure(failure, kind, status);
            Assert.Contains($"Reason {status}.", failure.Message, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task OversizedBody_IsRefusedUnread(string client, bool applicationHttpClient)
    {
        using var body = new CountingStream(length: 8L << 30);

        var failure = await FailureOf(client, (_, _) => Task.FromResult(Declared(body)), applicationHttpClient);

        AssertFailure(failure, HonuaFailureKind.InvalidResponse, status: null);
        Assert.Equal(0, body.BytesRead);

        static HttpResponseMessage Declared(Stream content)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(content) };
            response.Content.Headers.ContentLength = 8L << 30;
            return response;
        }
    }

    [Theory]
    [MemberData(nameof(BoundedDocuments))]
    public async Task BodyThatGrowsPastTheLimit_IsNotReadToItsEnd(string client)
    {
        using var body = new CountingStream(length: 96L << 20);

        var failure = await FailureOf(
            client,
            (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) }),
            applicationHttpClient: true);

        AssertFailure(failure, HonuaFailureKind.InvalidResponse, status: null);
        Assert.InRange(body.BytesRead, 64L << 20, 65L << 20);
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task ServerThatDoesNotAnswer_IsATimeout(string client, bool applicationHttpClient)
    {
        var failure = await FailureOf(client, NoAnswer, applicationHttpClient);

        AssertFailure(failure, HonuaFailureKind.Timeout, status: null);
        Assert.Contains("https://gis.example.test", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task UnreachableServer_IsATransportFailure(string client, bool applicationHttpClient)
    {
        var refused = new HttpRequestException(HttpRequestError.ConnectionError, "Connection refused");

        var failure = await FailureOf(client, (_, _) => throw refused, applicationHttpClient);

        AssertFailure(failure, HonuaFailureKind.Transport, status: null);
        Assert.Contains("Connection refused", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task CallerWhoCancels_GetsOperationCanceled(string client, bool applicationHttpClient)
    {
        using var caller = new CancellationTokenSource(ShortTimeout);
        using var host = new RestClientHost(NoAnswer, new() { ApplicationHttpClient = applicationHttpClient }) { Caller = caller.Token };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RestClientCalls.Reads[client](host));
    }

    private static readonly IReadOnlyDictionary<int, HonuaFailureKind> ProblemKinds = new Dictionary<int, HonuaFailureKind>
    {
        [401] = HonuaFailureKind.Authentication,
        [403] = HonuaFailureKind.Authorization,
        [404] = HonuaFailureKind.NotFound,
        [409] = HonuaFailureKind.Conflict,
        [422] = HonuaFailureKind.Validation,
        [429] = HonuaFailureKind.Throttled,
        [500] = HonuaFailureKind.Server,
        [503] = HonuaFailureKind.Unavailable,
    };

    private static async Task AssertKeepsThePrefixAsync(Func<RestClientHost, Task> call, bool applicationHttpClient)
    {
        var atTheRoot = await FirstRequestOf(call, new("https://gis.example.test"), applicationHttpClient);

        foreach (var address in new[] { "https://gis.example.test/city/gis", "https://gis.example.test/city/gis/" })
        {
            var belowThePrefix = await FirstRequestOf(call, new(address), applicationHttpClient);

            Assert.Equal("/city/gis" + atTheRoot, belowThePrefix);
        }
    }

    private static async Task<string> FirstRequestOf(Func<RestClientHost, Task> call, Uri address, bool applicationHttpClient)
    {
        string? requested = null;
        using var host = new RestClientHost(Record, new() { Address = address, ApplicationHttpClient = applicationHttpClient });

        await Assert.ThrowsAnyAsync<HonuaException>(() => call(host));

        return requested!;

        Task<HttpResponseMessage> Record(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            requested ??= request.RequestUri!.PathAndQuery;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden) { Content = new StringContent("{}") });
        }
    }

    private static void AssertFailure(HonuaException failure, HonuaFailureKind kind, int? status)
    {
        Assert.Equal((kind, status), (failure.FailureKind, failure.HttpStatus));
    }

    private static async Task<HonuaException> FailureOf(string client, ServerReply reply, bool applicationHttpClient)
    {
        using var host = CreateHost(reply, applicationHttpClient);
        return await Assert.ThrowsAnyAsync<HonuaException>(() => RestClientCalls.Reads[client](host).WaitAsync(TimeSpan.FromSeconds(30)));
    }

    private static RestClientHost CreateHost(ServerReply reply, bool applicationHttpClient) => new(
        reply,
        new() { ApplicationHttpClient = applicationHttpClient, Timeout = reply == NoAnswer ? ShortTimeout : null });

    private static ServerReply Reply(HttpStatusCode status, string body, string mediaType) => (_, _) =>
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8) };
        response.Content.Headers.ContentType = MediaTypeHeaderValue.Parse(mediaType);
        return Task.FromResult(response);
    };

    private static TheoryData<string, bool> WithBothHttpClients(IEnumerable<string> clients)
    {
        var rows = new TheoryData<string, bool>();
        foreach (var client in clients)
        {
            rows.Add(client, false);
            rows.Add(client, true);
        }

        return rows;
    }
}
