// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Abstractions.Tests.Http;

public sealed class RequestLimitsTests
{
    private static readonly HttpRequestMessage Post = new(HttpMethod.Post, "https://user:secret@gis.example.test/edits?token=abc");

    [Fact]
    public void ServerInAMessage_HasNoCredentials() =>
        Assert.Equal("https://gis.example.test", HttpTransport.Origin(Post));

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, false)]
    [InlineData(HttpStatusCode.BadGateway, true)]
    public void TransportFailureWithAStatus_TellsWhetherTheWriteMayHaveCommitted(HttpStatusCode status, bool mayHaveCommitted)
    {
        var failure = HonuaHttpFailure.FromTransport(new HttpRequestException("refused", null, status), Post);

        Assert.Equal(status, failure.StatusCode);
        Assert.Equal(mayHaveCommitted, failure.Receipt!.WriteMayHaveCommitted);
    }

    [Fact]
    public async Task CancelingAfterTheBodyWasDisposed_EndsTheReadWithoutAnotherError()
    {
        using var caller = new CancellationTokenSource();
        var limits = new RequestLimits(Post, new RequestTimeouts(TimeSpan.FromMinutes(1)));
        var body = new GuardedResponseStream(new SilentStream(), limits);

        var read = body.ReadAsync(new byte[1], caller.Token).AsTask();
        await body.DisposeAsync();
        await caller.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read);
    }

    private sealed class SilentStream : MemoryStream
    {
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return 0;
        }
    }
}
