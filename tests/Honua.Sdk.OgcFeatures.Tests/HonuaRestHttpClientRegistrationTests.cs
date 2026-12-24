// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Auth;
using Honua.Sdk.Internal.Http;
using Honua.Sdk.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

namespace Honua.Sdk.OgcFeatures.Tests;

/// <summary>
/// Unit coverage for the shared <see cref="HonuaRestHttpClientRegistration"/> helper
/// (AUD-082). The helper centralizes the primary-handler + resilience block that every
/// REST <c>ServiceCollectionExtensions</c> previously copy-pasted, so these tests pin
/// its behavior directly rather than through any single client registration.
/// </summary>
public sealed class HonuaRestHttpClientRegistrationTests
{
    [Fact]
    public async Task ConfigureHonuaRestHttpClient_WithDefaultRetry_RetriesTransientSafeMethods()
    {
        var handler = new CountingHandler(failuresBeforeSuccess: 2);
        var options = new TestClientOptions
        {
            // Default 100 s budget + retry enabled is the configuration that must
            // build a valid resilience pipeline (no OptionsValidationException).
            PrimaryHttpMessageHandlerFactory = () => handler,
        };

        using var provider = BuildProvider(options, retryRules: null);
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        using var response = await client.GetAsync(new Uri("https://example.test/collections"), CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, handler.Attempts);
    }

    [Fact]
    public async Task ConfigureHonuaRestHttpClient_RetriesTransportFailuresBeforeNormalization()
    {
        var handler = new TransportFailureHandler(failuresBeforeSuccess: 2);
        var options = new TestClientOptions
        {
            PrimaryHttpMessageHandlerFactory = () => handler,
        };

        using var provider = BuildProvider(options, retryRules: null);
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        using var response = await client.GetAsync(
            new Uri("https://example.test/collections"), CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, handler.Attempts);
    }

    [Fact]
    public async Task ConfigureHonuaRestHttpClient_WhenTransportRetriesAreExhausted_NormalizesFailure()
    {
        var handler = new TransportFailureHandler(failuresBeforeSuccess: int.MaxValue);
        var options = new TestClientOptions
        {
            MaxRetryAttempts = 3,
            PrimaryHttpMessageHandlerFactory = () => handler,
        };

        using var provider = BuildProvider(options, retryRules: null);
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        var exception = await Assert.ThrowsAsync<HonuaHttpException>(() =>
            client.GetAsync(new Uri("https://example.test/collections"), CancellationToken.None));

        Assert.Equal(options.MaxRetryAttempts, handler.Attempts);
        Assert.IsType<HttpRequestException>(exception.InnerException);
    }

    [Fact]
    public async Task ConfigureHonuaRestHttpClient_WhenRetriesAreExhausted_UsesConfiguredTotalAttempts()
    {
        var handler = new CountingHandler(failuresBeforeSuccess: int.MaxValue);
        var options = new TestClientOptions
        {
            MaxRetryAttempts = 3,
            PrimaryHttpMessageHandlerFactory = () => handler,
        };

        using var provider = BuildProvider(
            options,
            new HonuaRetryRules(
                retry =>
                {
                    retry.Delay = TimeSpan.Zero;
                    retry.UseJitter = false;
                    retry.ShouldHandle = args =>
                        ValueTask.FromResult(HttpClientResiliencePredicates.IsTransient(args.Outcome));
                },
                MayRepeat: _ => true));
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        using var response = await client.GetAsync(
            new Uri("https://example.test/collections"), CancellationToken.None);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(options.MaxRetryAttempts, handler.Attempts);
    }

    [Fact]
    public async Task ConfigureHonuaRestHttpClient_WithDefaultRetry_DoesNotRetryUnsafePost()
    {
        var handler = new CountingHandler(failuresBeforeSuccess: int.MaxValue);
        var options = new TestClientOptions
        {
            PrimaryHttpMessageHandlerFactory = () => handler,
        };

        using var provider = BuildProvider(options, retryRules: null);
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        using var response = await client.PostAsync(
            new Uri("https://example.test/query"), content: null, CancellationToken.None);

        // The default policy (DisableForUnsafeHttpMethods) must not retry POST.
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(1, handler.Attempts);
    }

    [Fact]
    public async Task ConfigureHonuaRestHttpClient_RequestThatIsNotRepeated_GetsTheWholeTimeout()
    {
        var options = new TestClientOptions
        {
            Timeout = TimeSpan.FromSeconds(10),
            PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(async (_, cancellationToken) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(5), cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }),
        };
        using var provider = BuildProvider(options, retryRules: null);
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        using var response = await client.PostAsync(new Uri("https://example.test/items"), content: null, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ConfigureHonuaRestHttpClient_FirstAttemptOfAReadHangs_LeavesTimeForTheSecond()
    {
        var attempts = 0;
        var options = new TestClientOptions
        {
            Timeout = TimeSpan.FromSeconds(10),
            PrimaryHttpMessageHandlerFactory = () => new MockHttpHandler(async (_, cancellationToken) =>
            {
                await Task.Delay(++attempts == 1 ? Timeout.InfiniteTimeSpan : TimeSpan.Zero, cancellationToken);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }),
        };
        using var provider = BuildProvider(options, retryRules: null);
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        using var response = await client.GetAsync(new Uri("https://example.test/items"));

        Assert.Equal((HttpStatusCode.OK, 2), (response.StatusCode, attempts));
    }

    [Fact]
    public async Task ConfigureHonuaRestHttpClient_WithCustomRetry_RetriesPost()
    {
        var handler = new CountingHandler(failuresBeforeSuccess: 2);
        var options = new TestClientOptions
        {
            PrimaryHttpMessageHandlerFactory = () => handler,
        };

        // A caller-supplied retry hook (as GeoServices uses for its idempotent
        // /query POST fallback) overrides the default safe-method-only policy.
        using var provider = BuildProvider(
            options,
            new HonuaRetryRules(
                retry => retry.ShouldHandle = args => ValueTask.FromResult(HttpClientResiliencePredicates.IsTransient(args.Outcome)),
                MayRepeat: _ => true));
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        using var response = await client.PostAsync(
            new Uri("https://example.test/query"), content: null, CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, handler.Attempts);
    }

    [Fact]
    public async Task ConfigureHonuaRestHttpClient_WithRetryDisabled_DoesNotRetry()
    {
        var handler = new CountingHandler(failuresBeforeSuccess: int.MaxValue);
        var options = new TestClientOptions
        {
            EnableRetry = false,
            PrimaryHttpMessageHandlerFactory = () => handler,
        };

        using var provider = BuildProvider(options, retryRules: null);
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        using var response = await client.GetAsync(new Uri("https://example.test/collections"), CancellationToken.None);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(1, handler.Attempts);
    }

    [Theory]
    [InlineData("text/event-stream")]
    [InlineData("application/octet-stream")]
    public async Task ConfigureHonuaRestHttpClient_BodyThatPausesForLessThanTheTimeout_IsReadInFull(string mediaType)
    {
        var options = new TestClientOptions
        {
            Timeout = TimeSpan.FromSeconds(1),
            PrimaryHttpMessageHandlerFactory = () => new DelayedStreamHandler(mediaType, TimeSpan.FromMilliseconds(700)),
        };

        using var provider = BuildProvider(options, retryRules: null);
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("https://example.test/stream"));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, CancellationToken.None);
        var body = await response.Content.ReadAsStringAsync(CancellationToken.None);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("data: first\n\ndata: second\n\n", body);
    }

    [Fact]
    public async Task ConfigureHonuaRestHttpClient_BodyThatPausesForLongerThanTheTimeout_FailsWithTimeoutKind()
    {
        var options = new TestClientOptions
        {
            Timeout = TimeSpan.FromMilliseconds(200),
            PrimaryHttpMessageHandlerFactory = () => new DelayedStreamHandler("text/event-stream", TimeSpan.FromSeconds(5)),
        };

        using var provider = BuildProvider(options, retryRules: null);
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("https://example.test/slow"));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, CancellationToken.None);

        var failure = await Assert.ThrowsAsync<HonuaHttpException>(() =>
            response.Content.ReadAsStringAsync(CancellationToken.None));
        Assert.Equal(HonuaFailureKind.Timeout, failure.FailureKind);
        Assert.Contains("https://example.test sent no data for 200 ms", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ConfigureHonuaRestHttpClient_OpenCircuit_FailsWithTransportKindWithoutSending()
    {
        var handler = new CountingHandler(failuresBeforeSuccess: int.MaxValue);
        var options = new TestClientOptions { PrimaryHttpMessageHandlerFactory = () => handler };
        using var provider = BuildProvider(options, retryRules: null);
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");
        var endpoint = new Uri("https://example.test/edits");

        HonuaHttpException? failure = null;
        for (var request = 0; request < 200 && failure is null; request++)
        {
            failure = await Record.ExceptionAsync(async () =>
            {
                using var response = await client.PostAsync(endpoint, content: null, CancellationToken.None);
            }) as HonuaHttpException;
        }

        Assert.NotNull(failure);
        Assert.Equal(HonuaFailureKind.Transport, failure.FailureKind);
        Assert.False(failure.FailureReceipt.WriteMayHaveCommitted);
        Assert.Contains("https://example.test are paused", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ResponseStream_SynchronousRead_ReadsDataDirectly()
    {
        var options = new TestClientOptions
        {
            Timeout = TimeSpan.FromSeconds(2),
            MaxRetryAttempts = 2,
            PrimaryHttpMessageHandlerFactory = () => new SyncPayloadHandler("hello-sync"),
        };

        using var provider = BuildProvider(options, retryRules: null);
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        using var response = await client.GetAsync(
            new Uri("https://example.test/sync"),
            HttpCompletionOption.ResponseHeadersRead,
            CancellationToken.None);
        using var stream = await response.Content.ReadAsStreamAsync(CancellationToken.None);
        var buffer = new byte[32];
        var read = stream.Read(buffer, 0, buffer.Length);

        Assert.Equal("hello-sync", Encoding.UTF8.GetString(buffer, 0, read));
    }

    [Fact]
    public async Task ResponseStream_SynchronousRead_UnblocksAndThrowsWhenDeadlineElapses()
    {
        var options = new TestClientOptions
        {
            Timeout = TimeSpan.FromSeconds(1),
            MaxRetryAttempts = 2,
            PrimaryHttpMessageHandlerFactory = () => new BlockingSyncStreamHandler(),
        };

        using var provider = BuildProvider(options, retryRules: null);
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        using var response = await client.GetAsync(
            new Uri("https://example.test/block"),
            HttpCompletionOption.ResponseHeadersRead,
            CancellationToken.None);
        using var stream = await response.Content.ReadAsStreamAsync(CancellationToken.None);

        Assert.Equal(
            HonuaFailureKind.Timeout,
            Assert.Throws<HonuaHttpException>(() => stream.Read(new byte[16], 0, 16)).FailureKind);
    }

    [Fact]
    public async Task TelemetryHandler_TransportFailure_DoesNotLeakRawExceptionMessageIntoActivityStatus()
    {
        const string secret = "super-secret-query-token-999";
        List<Activity> stopped = [];
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == HonuaTelemetry.SourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = stopped.Add,
        };
        ActivitySource.AddActivityListener(listener);

        var options = new TestClientOptions
        {
            EnableRetry = false,
            PrimaryHttpMessageHandlerFactory = () => new ThrowingMessageHandler(
                () => new HttpRequestException($"Request to https://example.test/query?token={secret} failed")),
        };

        using var provider = BuildProvider(options, retryRules: null);
        var client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");

        await Assert.ThrowsAsync<HonuaHttpException>(() =>
            client.GetAsync(new Uri($"https://example.test/query?token={secret}"), CancellationToken.None));

        var span = Assert.Single(stopped, a => a.OperationName == "honua.http GET");
        Assert.Equal(ActivityStatusCode.Error, span.Status);
        Assert.Equal(nameof(HonuaHttpException), span.GetTagItem("error.type"));
        Assert.Equal(nameof(HonuaHttpException), span.StatusDescription);
        Assert.DoesNotContain(secret, span.StatusDescription ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ActorSessionClient_WithDiResiliencePipeline_ClassifiesHonuaHttpExceptionAsUnavailable()
    {
        var options = new TestClientOptions
        {
            EnableRetry = false,
            PrimaryHttpMessageHandlerFactory = () => new ThrowingMessageHandler(
                () => new HttpRequestException("Connection refused", null, HttpStatusCode.BadGateway)),
        };

        using var provider = BuildProvider(options, retryRules: null);
        var http = provider.GetRequiredService<IHttpClientFactory>().CreateClient("test");
        var actorClient = new HonuaActorSessionClient(http);

        var outcome = await actorClient.TryGetSessionAsync();

        Assert.False(outcome.IsVerified);
        Assert.Equal(HonuaActorSessionStatus.Unavailable, outcome.Status);
        Assert.Equal(502, outcome.HttpStatus);
        Assert.NotNull(outcome.FailureReceipt);
        Assert.Equal(HonuaFailureKind.Unavailable, outcome.FailureReceipt!.Kind);
    }

    private static ServiceProvider BuildProvider(
        IHonuaClientOptions options,
        HonuaRetryRules? retryRules)
    {
        var services = new ServiceCollection();
        services
            .AddHttpClient("test", client => client.BaseAddress = options.BaseAddress)
            .ConfigureHonuaRestHttpClient(options, retryRules);

        return services.BuildServiceProvider();
    }

    private sealed class TestClientOptions : IHonuaClientOptions
    {
        public Uri? BaseAddress { get; set; } = new("https://example.test");

        public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(100);

        public TimeSpan? TotalTimeout { get; set; }

        public bool EnableRetry { get; set; } = true;

        public int MaxRetryAttempts { get; set; } = 3;

        public Func<HttpMessageHandler>? PrimaryHttpMessageHandlerFactory { get; set; }
    }

    private sealed class CountingHandler : HttpMessageHandler
    {
        private readonly int _failuresBeforeSuccess;
        private int _attempts;

        public CountingHandler(int failuresBeforeSuccess) => _failuresBeforeSuccess = failuresBeforeSuccess;

        public int Attempts => _attempts;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var attempt = Interlocked.Increment(ref _attempts);
            var status = attempt <= _failuresBeforeSuccess
                ? HttpStatusCode.ServiceUnavailable
                : HttpStatusCode.OK;
            return Task.FromResult(new HttpResponseMessage(status));
        }
    }

    private sealed class TransportFailureHandler : HttpMessageHandler
    {
        private readonly int _failuresBeforeSuccess;
        private int _attempts;

        public TransportFailureHandler(int failuresBeforeSuccess) => _failuresBeforeSuccess = failuresBeforeSuccess;

        public int Attempts => _attempts;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var attempt = Interlocked.Increment(ref _attempts);
            if (attempt <= _failuresBeforeSuccess)
            {
                throw new HttpRequestException("simulated transport failure");
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private sealed class ThrowingMessageHandler(Func<Exception> exceptionFactory) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => throw exceptionFactory();
    }

    private sealed class SyncPayloadHandler(string payload) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(payload))),
            };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
            return Task.FromResult(response);
        }
    }

    private sealed class BlockingSyncStreamHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new BlockingUntilDisposedStream()),
            };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            return Task.FromResult(response);
        }
    }

    private sealed class BlockingUntilDisposedStream : Stream
    {
        private readonly ManualResetEventSlim _disposed = new(false);
        private int _disposeState;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            _disposed.Wait(TimeSpan.FromSeconds(10));
            throw new ObjectDisposedException(nameof(BlockingUntilDisposedStream));
        }

        public override int Read(Span<byte> buffer)
        {
            _disposed.Wait(TimeSpan.FromSeconds(10));
            throw new ObjectDisposedException(nameof(BlockingUntilDisposedStream));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && Interlocked.Exchange(ref _disposeState, 1) == 0)
            {
                _disposed.Set();
                _disposed.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    private sealed class DelayedStreamHandler(string mediaType, TimeSpan delayBeforeSecondChunk) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new DelayedTwoChunkStream(delayBeforeSecondChunk)),
            };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
            return Task.FromResult(response);
        }
    }

    private sealed class DelayedTwoChunkStream(TimeSpan delay) : Stream
    {
        private static readonly byte[] FirstChunk = Encoding.UTF8.GetBytes("data: first\n\n");
        private static readonly byte[] SecondChunk = Encoding.UTF8.GetBytes("data: second\n\n");
        private int _stage;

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
            if (_stage == 0)
            {
                _stage = 1;
                FirstChunk.CopyTo(buffer.Span);
                return FirstChunk.Length;
            }

            if (_stage == 1)
            {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                _stage = 2;
                SecondChunk.CopyTo(buffer.Span);
                return SecondChunk.Length;
            }

            return 0;
        }
    }
}
