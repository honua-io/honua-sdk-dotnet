// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Net;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Testing;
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
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new PacedContent([], Timeout.InfiniteTimeSpan) });

    public static TheoryData<string> Clients => [.. RestClientCalls.Reads.Keys];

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
            using var host = new RestClientHost(reply, enableRetry: true) { Caller = caller.Token };

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RestClientCalls.Reads[client](host));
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
        using var host = new RestClientHost(reply, ShortTimeout, enableRetry);
        return await Assert.ThrowsAnyAsync<HonuaHttpException>(() =>
            RestClientCalls.Reads[client](host).WaitAsync(TimeSpan.FromSeconds(10)));
    }
}
