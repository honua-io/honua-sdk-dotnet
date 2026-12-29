// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Spec;
using Honua.Sdk.Spec.Models;
using Honua.Sdk.Testing;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

public sealed class SlowResponseTests
{
    private const int Pieces = 25;
    private const string FinalEvent = """data: {"sequence":99,"kind":"ApplyCompleted","applyToken":"a","timestamp":"2026-04-29T07:00:01Z"}""";
    private const string ProgressEvent = """data: {"sequence":1,"kind":"Running","applyToken":"a","timestamp":"2026-04-29T07:00:00Z"}""";

    private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PieceInterval = TimeSpan.FromMilliseconds(200);
    private static readonly SpecDocumentRequest Document = new() { GrammarVersion = "1", ProcessFamilyVersion = "1" };

    private readonly ManualClock _clock = new();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StreamAndDownloadLongerThanTheTimeout_CompleteWhileDataArrives(bool enableRetry)
    {
        using var host = new RestClientHost(ReplySlowly, new() { Clock = _clock, Timeout = OneSecond, EnableRetry = enableRetry });
        var client = host.Client<HonuaSpecClient>();

        Assert.Equal(Pieces, (await ReadEventsAsync(client)).Count);
        Assert.Equal(Pieces, (await client.GetArtifactAsync("hash")).Content.Length);
    }

    [Fact]
    public async Task TotalTimeout_EndsAStreamAndADownloadThatStillSendData()
    {
        using var host = new RestClientHost(ReplySlowly, new() { Clock = _clock, Timeout = OneSecond, TotalTimeout = TimeSpan.FromMilliseconds(500) });
        var client = host.Client<HonuaSpecClient>();

        AssertTotalTimeout(await Assert.ThrowsAnyAsync<HonuaHttpException>(() => ReadEventsAsync(client)));
        AssertTotalTimeout(await Assert.ThrowsAnyAsync<HonuaHttpException>(() => client.GetArtifactAsync("hash")));
    }

    [Fact]
    public async Task ApplyStreamThatEndsWithoutItsFinalEvent_Throws()
    {
        using var host = new RestClientHost((_, _) => Task.FromResult(Reply("text/event-stream", [Event(ProgressEvent)])));

        var failure = await Assert.ThrowsAnyAsync<HonuaHttpException>(() => ReadEventsAsync(host.Client<HonuaSpecClient>()));

        Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
        Assert.True(failure.FailureReceipt.WriteMayHaveCommitted);
        Assert.Contains("ended before its final event", failure.Message, StringComparison.Ordinal);
    }

    private static void AssertTotalTimeout(HonuaHttpException failure)
    {
        Assert.Equal(HonuaFailureKind.Timeout, failure.FailureKind);
        Assert.Contains("did not finish within 500 ms. The client option TotalTimeout", failure.Message, StringComparison.Ordinal);
    }

    private static async Task<List<SpecApplyEvent>> ReadEventsAsync(HonuaSpecClient client)
    {
        await using var stream = await client.ApplyAsync(Document);
        List<SpecApplyEvent> events = [];
        await foreach (var applied in stream.Events)
        {
            events.Add(applied);
        }

        return events;
    }

    private Task<HttpResponseMessage> ReplySlowly(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(request.Method == HttpMethod.Post
            ? Reply("text/event-stream", [.. Enumerable.Repeat(Event(ProgressEvent), Pieces - 1), Event(FinalEvent)])
            : Reply("application/octet-stream", [.. Enumerable.Repeat(new byte[] { 1 }, Pieces)]));

    private static byte[] Event(string data) => Encoding.UTF8.GetBytes(data + "\n\n");

    private HttpResponseMessage Reply(string mediaType, byte[][] pieces)
    {
        var content = new PacedContent(pieces, LetAPieceArriveAsync);
        content.Headers.ContentType = new(mediaType);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private Task LetAPieceArriveAsync(CancellationToken cancellationToken)
    {
        _clock.Advance(PieceInterval);
        return Task.CompletedTask;
    }
}
