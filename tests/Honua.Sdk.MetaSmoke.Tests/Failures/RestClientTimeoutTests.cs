// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Testing;
using Polly.Timeout;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

public sealed class RestClientTimeoutTests
{
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromMilliseconds(100);

    private static readonly ServerReply NoAnswer = async (_, token) =>
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, token);
        throw new UnreachableException();
    };

    private static readonly ServerReply SilentBody = (_, _) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new PacedContent([], token => Task.Delay(Timeout.InfiniteTimeSpan, token)) });

    public static TheoryData<string> Clients => [.. RestClientCalls.Reads.Keys];

    // FormPackage runs on the application's own HttpClient, which has no retry pipeline to reject an attempt.
    public static TheoryData<string> ClientsWithARetryPipeline => [.. RestClientCalls.Reads.Keys.Where(client => client != "FormPackage")];

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task ServerThatDoesNotAnswer_FailsWithTheTimeoutSetting(string client)
    {
        AssertTimeout(await FailureOf(client, NoAnswer, enableRetry: false));
        AssertTimeout(await FailureOf(client, NoAnswer, enableRetry: true));
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task BodyThatStaysSilent_FailsWithTheTimeoutSetting(string client)
    {
        AssertTimeout(await FailureOf(client, SilentBody, enableRetry: true));
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task CanceledCaller_GetsOperationCanceled(string client)
    {
        foreach (var reply in new[] { NoAnswer, SilentBody })
        {
            using var caller = new CancellationTokenSource(ShortTimeout);
            using var host = new RestClientHost(reply, new() { EnableRetry = true }) { Caller = caller.Token };

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RestClientCalls.Reads[client](host));
        }
    }

    [Theory]
    [MemberData(nameof(ClientsWithARetryPipeline))]
    public async Task CallerWhoCancelsAsTheTimeRunsOut_GetsOperationCanceled(string client)
    {
        using var caller = new CancellationTokenSource();
        using var host = new RestClientHost(CancelAsTimeRunsOut) { Caller = caller.Token };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RestClientCalls.Reads[client](host));

        async Task<HttpResponseMessage> CancelAsTimeRunsOut(HttpRequestMessage request, CancellationToken token)
        {
            await caller.CancelAsync();
            throw new TimeoutRejectedException();
        }
    }

    private static void AssertTimeout(HonuaHttpException failure)
    {
        Assert.Equal(HonuaFailureKind.Timeout, failure.FailureKind);
        Assert.Null(failure.StatusCode);
        Assert.Contains("https://gis.example.test", failure.Message, StringComparison.Ordinal);
        Assert.Contains("Timeout (100 ms) sets this limit", failure.Message, StringComparison.Ordinal);
    }

    private static async Task<HonuaHttpException> FailureOf(string client, ServerReply reply, bool enableRetry)
    {
        using var host = new RestClientHost(reply, new() { Timeout = ShortTimeout, EnableRetry = enableRetry });
        return await Assert.ThrowsAnyAsync<HonuaHttpException>(() =>
            RestClientCalls.Reads[client](host).WaitAsync(TimeSpan.FromSeconds(10)));
    }
}
