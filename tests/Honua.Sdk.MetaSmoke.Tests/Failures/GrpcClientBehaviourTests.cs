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
        // gRPC maps both 429 and 503 from a proxy to its Unavailable status.
        foreach (var (status, kind) in new Dictionary<int, HonuaFailureKind>
        {
            [401] = HonuaFailureKind.Authentication,
            [403] = HonuaFailureKind.Authorization,
            [429] = HonuaFailureKind.Unavailable,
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

    private static HttpResponseMessage WebReply(HttpStatusCode status)
    {
        var response = new HttpResponseMessage(status) { Version = HttpVersion.Version20, Content = new StringContent("<html>Sign in</html>") };
        response.Content.Headers.ContentType = new MediaTypeHeaderValue("text/html");
        return response;
    }

    private static async Task<HonuaException> FailureOf(string client, ServerReply reply)
    {
        using var host = new RestClientHost(reply, new() { Timeout = reply == NoAnswer ? ShortTimeout : null });
        return await Assert.ThrowsAnyAsync<HonuaException>(() => GrpcClientCalls.Reads[client](host).WaitAsync(TimeSpan.FromSeconds(30)));
    }
}
