// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using Honua.Sdk.Abstractions;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

public sealed class GrpcClientBehaviourTests
{
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromMilliseconds(100);

    private static readonly ServerReply NoAnswer = async (_, token) =>
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, token);
        return new HttpResponseMessage(HttpStatusCode.OK);
    };

    public static TheoryData<string> Clients => [.. GrpcClientCalls.Reads.Keys];

    public static TheoryData<string, int, HonuaFailureKind> GrpcStatuses
    {
        get
        {
            var rows = new TheoryData<string, int, HonuaFailureKind>();
            foreach (var client in GrpcClientCalls.Reads.Keys)
            {
                rows.Add(client, 16, HonuaFailureKind.Authentication);
                rows.Add(client, 7, HonuaFailureKind.Authorization);
                rows.Add(client, 5, HonuaFailureKind.NotFound);
                rows.Add(client, 6, HonuaFailureKind.Conflict);
                rows.Add(client, 3, HonuaFailureKind.Validation);
                rows.Add(client, 8, HonuaFailureKind.Throttled);
                rows.Add(client, 13, HonuaFailureKind.Server);
                rows.Add(client, 14, HonuaFailureKind.Unavailable);
            }

            return rows;
        }
    }

    [Theory]
    [MemberData(nameof(GrpcStatuses))]
    public async Task ServerStatus_GivesTheKindAndTheReason(string client, int status, HonuaFailureKind kind)
    {
        var failure = await FailureOf(client, (_, _) => Task.FromResult(GrpcReply(status, "Layer parcels is private.")));

        Assert.Equal((kind, null), (failure.FailureKind, failure.HttpStatus));
        Assert.Contains("Layer parcels is private.", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task ProxyRefusal_GivesItsKind(string client)
    {
        foreach (var (status, kind) in new Dictionary<int, HonuaFailureKind>
        {
            [401] = HonuaFailureKind.Authentication,
            [403] = HonuaFailureKind.Authorization,
            [429] = HonuaFailureKind.Throttled,
            [503] = HonuaFailureKind.Unavailable,
        })
        {
            var failure = await FailureOf(client, (_, _) => Task.FromResult(WebReply((HttpStatusCode)status)));

            Assert.Equal((status, kind), (status, failure.FailureKind));
        }
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task WebPageInsteadOfAnAnswer_IsAnInvalidResponse(string client)
    {
        var failure = await FailureOf(client, (_, _) => Task.FromResult(WebReply(HttpStatusCode.OK)));

        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task HttpAnswerInJson_KeepsTheServersExplanation(string client)
    {
        const string reason = "The catalogue is closed until 6 o’clock.";
        (int Status, string MediaType, string Body)[] answers =
        [
            (200, "application/json", $$"""{ "error": { "code": 500, "message": "{{reason}}", "details": [] } }"""),
            (400, "application/json", $$"""{ "message": "{{reason}}" }"""),
            (401, "application/problem+json", $$"""{"title":"Unauthorized","detail":"{{reason}}" }"""),
            (503, "application/problem+json", $$"""{"title":"Unavailable","detail":"{{reason}}" }"""),
        ];

        foreach (var (status, mediaType, body) in answers)
        {
            var failure = await FailureOf(client, (_, _) => Task.FromResult(Reply((HttpStatusCode)status, body, mediaType)));

            Assert.Contains(reason, failure.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(failure.FailureReceipt!.ProtocolMetadata.Initial.Keys, static name => name.Contains("explanation", StringComparison.Ordinal));
        }
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task HttpAnswerCutOffInItsBody_KeepsItsKind(string client)
    {
        var failure = await FailureOf(client, (_, _) =>
        {
            var reply = Reply(HttpStatusCode.Unauthorized, "", "application/json");
            reply.Content = new StreamContent(new CutOffStream()) { Headers = { ContentType = reply.Content.Headers.ContentType } };
            return Task.FromResult(reply);
        });

        Assert.Equal(HonuaFailureKind.Authentication, failure.FailureKind);
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task CallBelowAPathPrefix_KeepsThePrefix(string client)
    {
        List<string> requested = [];
        using var host = new RestClientHost(
            (request, _) =>
            {
                requested.Add(request.RequestUri!.AbsolutePath);
                return Task.FromResult(GrpcReply(5, "None."));
            },
            new() { Address = new("https://gis.example.test/city/gis") });

        await Assert.ThrowsAnyAsync<HonuaException>(() => GrpcClientCalls.Reads[client](host));

        Assert.Matches("^/city/gis/[a-zA-Z0-9.]+/[a-zA-Z]+$", Assert.Single(requested));
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task ServerThatDoesNotAnswer_IsATimeout(string client)
    {
        Assert.Equal(HonuaFailureKind.Timeout, (await FailureOf(client, NoAnswer)).FailureKind);
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task UnreachableServer_IsATransportFailure(string client)
    {
        var refused = new HttpRequestException(HttpRequestError.ConnectionError, "Connection refused");

        Assert.Equal(HonuaFailureKind.Transport, (await FailureOf(client, (_, _) => throw refused)).FailureKind);
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task CallerWhoCancels_GetsOperationCanceled(string client)
    {
        using var caller = new CancellationTokenSource(ShortTimeout);
        using var host = new RestClientHost(NoAnswer) { Caller = caller.Token };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => GrpcClientCalls.Reads[client](host));
    }

    private static HttpResponseMessage GrpcReply(int status, string message)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Version = HttpVersion.Version20, Content = new ByteArrayContent([]) };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/grpc");
        response.Headers.Add("grpc-status", $"{status}");
        response.Headers.Add("grpc-message", message);
        return response;
    }

    private static HttpResponseMessage WebReply(HttpStatusCode status) => Reply(status, "<html>Sign in</html>", "text/html");

    private static HttpResponseMessage Reply(HttpStatusCode status, string body, string mediaType)
        => new(status) { Version = HttpVersion.Version20, Content = new StringContent(body, new MediaTypeHeaderValue(mediaType)) };

    private static async Task<HonuaException> FailureOf(string client, ServerReply reply)
    {
        using var host = new RestClientHost(reply, new() { Timeout = reply == NoAnswer ? ShortTimeout : null });
        return await Assert.ThrowsAnyAsync<HonuaException>(() => GrpcClientCalls.Reads[client](host).WaitAsync(TimeSpan.FromSeconds(30)));
    }

    private sealed class CutOffStream : MemoryStream
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
            => throw new IOException("The connection was cut off.");
    }
}
