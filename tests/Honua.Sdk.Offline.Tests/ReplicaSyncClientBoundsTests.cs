// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Net;
using System.Text;
using Honua.Sdk.Offline.Abstractions;

namespace Honua.Sdk.Offline.Tests;

public sealed class ReplicaSyncClientBoundsTests
{
    [Fact]
    public void Constructor_NonPositiveMaxResponseBytes_ThrowsArgumentOutOfRangeException()
    {
        using var http = new HttpClient();
        Assert.Throws<ArgumentOutOfRangeException>(() => new ReplicaSyncClient(http, maxResponseBytes: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new ReplicaSyncClient(http, maxResponseBytes: -1));
    }

    [Fact]
    public async Task CreateReplicaAsync_ResponseExceedingMaxBytes_ThrowsReplicaSyncException()
    {
        var payload = """{"replicaID":"r1","serverGen":1,"padding":"01234567890123456789"}""";
        using var handler = new DelegateHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/json"),
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") };
        var client = new ReplicaSyncClient(http, maxResponseBytes: 32);

        var ex = await Assert.ThrowsAsync<ReplicaSyncException>(() => client.CreateReplicaAsync("assets", "rep"));
        Assert.Contains("32-byte limit", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExtractChangesAsync_StreamedBodyWithoutContentLengthExceedingMaxBytes_ThrowsReplicaSyncException()
    {
        var payloadBytes = Encoding.UTF8.GetBytes("""{"serverGen":1,"layerChanges":[{"id":0,"deleteIds":[1,2,3,4,5,6,7,8,9,10]}]}""");
        using var handler = new DelegateHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new MemoryStream(payloadBytes)),
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.honua.test") };
        var client = new ReplicaSyncClient(http, maxResponseBytes: 24);

        var ex = await Assert.ThrowsAsync<ReplicaSyncException>(() => client.ExtractChangesAsync("assets", "rep"));
        Assert.Contains("24-byte limit", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExtractChangesAsync_StalledBody_HonorsHttpClientTimeout()
    {
        using var handler = new DelegateHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new StallingStream()),
        });
        using var http = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://api.honua.test"),
            Timeout = TimeSpan.FromMilliseconds(100),
        };
        var client = new ReplicaSyncClient(http);

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() => client.ExtractChangesAsync("assets", "rep"));
        Assert.Equal(HonuaFailureKind.Timeout, failure.FailureKind);
        Assert.Contains("HttpClient.Timeout (100 ms)", failure.Message, StringComparison.Ordinal);
    }

    private sealed class DelegateHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    private sealed class StallingStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
            return 0;
        }
    }
}
