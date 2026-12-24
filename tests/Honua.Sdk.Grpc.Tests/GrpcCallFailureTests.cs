// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Headers;
using Grpc.Core;
using Honua.Sdk.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public sealed class GrpcCallFailureTests
{
    private static readonly HttpRequestException Refused = new(HttpRequestError.ConnectionError, "Connection refused");
    private static readonly HttpRequestException CutOff = new(HttpRequestError.ResponseEnded, "The response ended prematurely.");
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromMilliseconds(100);

    [Fact]
    public async Task ServerThatDoesNotAnswer_FailsWithTimeoutKind()
    {
        using var client = CreateClient(NoAnswerAsync, ShortTimeout);

        var query = await Assert.ThrowsAsync<HonuaGrpcException>(() => QueryAsync(client));
        var edit = await Assert.ThrowsAsync<HonuaGrpcException>(() => EditAsync(client));

        Assert.Equal(HonuaFailureKind.Timeout, query.FailureKind);
        Assert.Contains("https://wrong-host.example.test did not finish within the client option Timeout (100 ms)", query.Message, StringComparison.Ordinal);
        Assert.False(query.FailureReceipt!.WriteMayHaveCommitted);
        Assert.True(edit.FailureReceipt!.WriteMayHaveCommitted);
    }

    [Fact]
    public async Task UnreachableServer_FailsWithTransportKindAndNothingWritten()
    {
        using var client = CreateClient(async (_, token) =>
        {
            await Task.Delay(3 * ShortTimeout, token);
            throw Refused;
        });

        var edit = await Assert.ThrowsAsync<HonuaGrpcException>(() => EditAsync(client));

        Assert.Equal(HonuaFailureKind.Transport, edit.FailureKind);
        Assert.Contains("https://wrong-host.example.test", edit.Message, StringComparison.Ordinal);
        Assert.False(edit.FailureReceipt!.WriteMayHaveCommitted);
    }

    [Fact]
    public async Task HostThatDoesNotServeGrpc_IsNamedInTheMessage()
    {
        using var client = CreateClient((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)));

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(() => QueryAsync(client));

        Assert.Contains("https://wrong-host.example.test", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Stream_AnsweredWithAnErrorInJson_KeepsTheServersExplanation()
    {
        const string body = """{"error":{"code":500,"message":"The layer is being rebuilt."}}""";
        using var client = CreateClient((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Version = HttpVersion.Version20,
            Content = new StringContent(body, new MediaTypeHeaderValue("application/json")),
        }));

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(() => CountPagesAsync(client));

        Assert.Contains("The layer is being rebuilt.", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExplanationThatDoesNotArrive_LeavesTheStatus()
    {
        using var client = CreateClient((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Version = HttpVersion.Version20,
            Content = new StreamContent(new Pipe().Reader.AsStream()) { Headers = { ContentType = new("application/json") } },
        }));

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(() => QueryAsync(client));

        Assert.Equal(HonuaFailureKind.Authentication, failure.FailureKind);
    }

    [Fact]
    public async Task ServerInAMessage_HasNoCredentials()
    {
        using var client = CreateClient((_, _) => throw Refused, address: "https://user:secret@wrong-host.example.test");

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(() => QueryAsync(client));

        Assert.Contains("https://wrong-host.example.test", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task StreamEndedByTheServersOwnDeadline_DoesNotBlameAClientOption()
    {
        var ended = new RpcException(new Status(StatusCode.DeadlineExceeded, "The query ran too long."));
        var client = CreateStreamClient(messages: 1, TimeSpan.Zero, new(), failure: ended);

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(() => CountPagesAsync(client));

        Assert.Equal(HonuaFailureKind.Timeout, failure.FailureKind);
        Assert.Contains("The query ran too long.", failure.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("client option", failure.Message, StringComparison.Ordinal);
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
        using var client = CreateClient(NoAnswerAsync);
        using var caller = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => QueryAsync(client, caller.Token));
    }

    [Fact]
    public async Task StreamLongerThanTheTimeout_CompletesWhileMessagesArrive()
    {
        var client = CreateStreamClient(messages: 8, TimeSpan.FromMilliseconds(100), new() { Timeout = TimeSpan.FromMilliseconds(400) });

        Assert.Equal(8, await CountPagesAsync(client));
    }

    [Fact]
    public async Task StreamThatStaysSilent_FailsWithTheTimeoutSetting()
    {
        var client = CreateStreamClient(messages: 1, TimeSpan.FromSeconds(30), new() { Timeout = TimeSpan.FromMilliseconds(100) });

        var failure = await Assert.ThrowsAsync<HonuaGrpcException>(() => CountPagesAsync(client));

        Assert.Equal(HonuaFailureKind.Timeout, failure.FailureKind);
        Assert.Contains("sent no data for 100 ms. The client option Timeout", failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(5)]
    public async Task StreamDeadline_IsTheTotalTimeout(int? minutes)
    {
        DateTime? deadline = null;
        var total = minutes is { } value ? TimeSpan.FromMinutes(value) : (TimeSpan?)null;
        var client = CreateStreamClient(messages: 1, TimeSpan.Zero, new() { TotalTimeout = total }, used => deadline = used);

        await CountPagesAsync(client);

        Assert.Equal(total is null, deadline is null);
        Assert.InRange(deadline ?? DateTime.UtcNow.AddMinutes(5), DateTime.UtcNow.AddMinutes(4), DateTime.UtcNow.AddMinutes(6));
    }

    private static async Task<int> CountPagesAsync(HonuaGrpcClient client)
    {
        var pages = 0;
        await foreach (var _ in client.QueryFeaturesStreamAsync(new Models.QueryFeaturesRequest { ServiceId = "parcels", LayerId = 0 }))
        {
            pages++;
        }

        return pages;
    }

    private static HonuaGrpcClient CreateStreamClient(
        int messages, TimeSpan interval, HonuaGrpcClientOptions options, Action<DateTime?>? onDeadline = null, RpcException? failure = null)
    {
        var service = new Mock<Proto.FeatureService.FeatureServiceClient>();
        service
            .Setup(c => c.QueryFeaturesStream(
                It.IsAny<Proto.QueryFeaturesRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Callback((Proto.QueryFeaturesRequest _, Metadata _, DateTime? deadline, CancellationToken _) => onDeadline?.Invoke(deadline))
            .Returns(new AsyncServerStreamingCall<Proto.FeaturePage>(
                new PacedReader(messages, interval, failure), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { }));
        return new HonuaGrpcClient(service.Object, options);
    }

    private static Task QueryAsync(HonuaGrpcClient client, CancellationToken cancellationToken = default) =>
        client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "parcels", LayerId = 0 }, cancellationToken);

    private static Task EditAsync(HonuaGrpcClient client) =>
        client.ApplyEditsAsync(new Models.ApplyEditsRequest { ServiceId = "parcels", LayerId = 0, Deletes = [1] });

    private static async Task<HttpResponseMessage> NoAnswerAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        return new HttpResponseMessage(HttpStatusCode.OK);
    }

    private static HonuaGrpcClient CreateClient(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reply,
        TimeSpan? timeout = null,
        string address = "https://wrong-host.example.test") =>
        new(Options.Create(new HonuaGrpcClientOptions
        {
            BaseAddress = new Uri(address),
            Timeout = timeout ?? TimeSpan.FromSeconds(30),
            EnableRetry = false,
            PrimaryHttpMessageHandlerFactory = () => new ScriptedHandler(reply),
        }));

    internal sealed class ScriptedHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            reply(request, cancellationToken);
    }

    private sealed class PacedReader(int messages, TimeSpan interval, RpcException? failure) : IAsyncStreamReader<Proto.FeaturePage>
    {
        private int _read;

        public Proto.FeaturePage Current => new() { IsLastPage = _read == messages };

        public async Task<bool> MoveNext(CancellationToken cancellationToken)
        {
            await Task.Delay(interval, cancellationToken);
            return failure is null ? _read++ < messages : throw failure;
        }
    }
}
