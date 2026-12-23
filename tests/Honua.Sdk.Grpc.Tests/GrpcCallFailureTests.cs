// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Grpc.Core;
using Honua.Sdk.Abstractions;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Grpc.Tests;

public sealed class GrpcCallFailureTests
{
    private static readonly HttpRequestException Refused = new(HttpRequestError.ConnectionError, "Connection refused");
    private static readonly HttpRequestException CutOff = new(HttpRequestError.ResponseEnded, "The response ended prematurely.");

    [Fact]
    public async Task ServerThatDoesNotAnswer_FailsWithTimeoutKind()
    {
        using var client = CreateClient(NoAnswerAsync);

        var query = await Assert.ThrowsAsync<HonuaGrpcException>(() => QueryAsync(client));
        var edit = await Assert.ThrowsAsync<HonuaGrpcException>(() => EditAsync(client));

        Assert.Equal(HonuaFailureKind.Timeout, query.FailureKind);
        Assert.False(query.FailureReceipt!.WriteMayHaveCommitted);
        Assert.True(edit.FailureReceipt!.WriteMayHaveCommitted);
    }

    [Fact]
    public async Task UnreachableServer_FailsWithTransportKindAndNothingWritten()
    {
        using var client = CreateClient((_, _) => throw Refused);

        var edit = await Assert.ThrowsAsync<HonuaGrpcException>(() => EditAsync(client));

        Assert.Equal(HonuaFailureKind.Transport, edit.FailureKind);
        Assert.False(edit.FailureReceipt!.WriteMayHaveCommitted);
    }

    [Fact]
    public async Task ConnectionCutOffAfterSending_MayHaveWritten()
    {
        using var client = CreateClient((_, _) => throw CutOff);

        var edit = await Assert.ThrowsAsync<HonuaGrpcException>(() => EditAsync(client));

        Assert.Equal(HonuaFailureKind.Transport, edit.FailureKind);
        Assert.True(edit.FailureReceipt!.WriteMayHaveCommitted);
    }

    [Fact]
    public async Task CanceledCaller_GetsOperationCanceled()
    {
        using var client = CreateClient(NoAnswerAsync, TimeSpan.FromSeconds(30));
        using var caller = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => QueryAsync(client, caller.Token));
    }

    private static Task QueryAsync(HonuaGrpcClient client, CancellationToken cancellationToken = default) =>
        client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "parcels", LayerId = 0 }, cancellationToken);

    private static Task EditAsync(HonuaGrpcClient client) =>
        client.ApplyEditsAsync(new Models.ApplyEditsRequest { ServiceId = "parcels", LayerId = 0 });

    private static async Task<HttpResponseMessage> NoAnswerAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        return new HttpResponseMessage(HttpStatusCode.OK);
    }

    private static HonuaGrpcClient CreateClient(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reply, TimeSpan? timeout = null) =>
        new(Options.Create(new HonuaGrpcClientOptions
        {
            BaseAddress = new Uri("https://wrong-host.example.test"),
            Timeout = timeout ?? TimeSpan.FromMilliseconds(100),
            EnableRetry = false,
            PrimaryHttpMessageHandlerFactory = () => new ScriptedHandler(reply),
        }));

    private sealed class ScriptedHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            reply(request, cancellationToken);
    }
}
