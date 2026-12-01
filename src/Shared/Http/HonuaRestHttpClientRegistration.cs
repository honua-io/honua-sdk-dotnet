// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using Honua.Sdk.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly.Timeout;

namespace Honua.Sdk.Internal.Http;

/// <summary>
/// Shared registration helper that applies the primary HTTP message handler and the
/// standard resilience pipeline that every Honua REST typed-client uses. Compiled as
/// linked source into each REST package (it depends on
/// <c>Microsoft.Extensions.Http.Resilience</c>, which the zero-dependency
/// <c>Honua.Sdk.Abstractions</c> contracts package deliberately does not reference),
/// so the security-relevant no-redirect default and the resilience/timeout math live
/// in exactly one place rather than being copy-pasted across the REST
/// <c>ServiceCollectionExtensions</c>.
/// </summary>
internal static class HonuaRestHttpClientRegistration
{
    public static IHttpClientBuilder ConfigureHonuaRestHttpClient<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        this IHttpClientBuilder httpBuilder,
        TOptions snapshot,
        Action<HttpRetryStrategyOptions>? configureRetry = null)
        where TOptions : class, IHonuaClientOptions
    {
        ArgumentNullException.ThrowIfNull(httpBuilder);
        ArgumentNullException.ThrowIfNull(snapshot);
        httpBuilder.ConfigurePrimaryHttpMessageHandler(sp =>
            (sp.GetService<IOptions<TOptions>>()?.Value.PrimaryHttpMessageHandlerFactory
                ?? snapshot.PrimaryHttpMessageHandlerFactory
                ?? HonuaHttpHandlerDefaults.CreateNoRedirectPrimaryHandler)());
        return ConfigureTelemetryAndResilience(httpBuilder, snapshot, configureRetry);
    }

    public static IHttpClientBuilder ConfigureNamedHonuaRestHttpClient<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        this IHttpClientBuilder httpBuilder,
        string optionsName,
        HonuaNamedHttpOptions<TOptions> registration)
        where TOptions : class, IHonuaClientOptions
    {
        ArgumentNullException.ThrowIfNull(httpBuilder);
        ArgumentNullException.ThrowIfNull(registration.Snapshot);
        httpBuilder.ConfigurePrimaryHttpMessageHandler(sp =>
            (sp.GetService<IOptionsMonitor<TOptions>>()?.Get(optionsName).PrimaryHttpMessageHandlerFactory
                ?? registration.Snapshot.PrimaryHttpMessageHandlerFactory
                ?? HonuaHttpHandlerDefaults.CreateNoRedirectPrimaryHandler)());
        return ConfigureTelemetryAndResilience(httpBuilder, registration.Snapshot, registration.ConfigureRetry);
    }

    internal static readonly HttpRequestOptionsKey<bool> BypassAttemptResponseTimeoutKey =
        new("Honua.Sdk.BypassAttemptResponseTimeout");
    /// <summary>
    /// Configures the shared Honua REST transport on <paramref name="httpBuilder"/>:
    /// the primary HTTP message handler (the caller-supplied
    /// <see cref="IHonuaClientOptions.PrimaryHttpMessageHandlerFactory"/> when present,
    /// otherwise the credential-safe no-redirect default) and, when
    /// <see cref="IHonuaClientOptions.EnableRetry"/> is set, the standard resilience
    /// pipeline with the shared timeout budget from <see cref="HonuaResilienceTimeouts"/>.
    /// That per-attempt budget also covers the response body, including streaming reads.
    /// </summary>
    /// <param name="httpBuilder">The typed-client builder to configure.</param>
    /// <param name="options">The captured client options snapshot.</param>
    /// <param name="configureRetry">
    /// Optional hook to customize the retry strategy. When <see langword="null"/> the
    /// default policy retries transient failures on safe HTTP methods only (via
    /// <c>DisableForUnsafeHttpMethods</c>). Clients with idempotent non-safe requests
    /// (for example the GeoServices <c>/query</c> POST fallback) supply their own
    /// predicate instead.
    /// </param>
    /// <returns>The same <paramref name="httpBuilder"/> for chaining.</returns>
    public static IHttpClientBuilder ConfigureHonuaRestHttpClient(
        this IHttpClientBuilder httpBuilder,
        IHonuaClientOptions options,
        Action<HttpRetryStrategyOptions>? configureRetry = null)
    {
        ArgumentNullException.ThrowIfNull(httpBuilder);
        ArgumentNullException.ThrowIfNull(options);

        if (options.PrimaryHttpMessageHandlerFactory is { } primaryHandlerFactory)
        {
            httpBuilder.ConfigurePrimaryHttpMessageHandler(primaryHandlerFactory);
        }
        else
        {
            // Disable auto-redirect by default so the custom X-API-Key header is
            // never forwarded to an attacker-controlled 30x redirect target.
            httpBuilder.ConfigurePrimaryHttpMessageHandler(
                HonuaHttpHandlerDefaults.CreateNoRedirectPrimaryHandler);
        }

        return ConfigureTelemetryAndResilience(httpBuilder, options, configureRetry);
    }

    private static IHttpClientBuilder ConfigureTelemetryAndResilience(
        IHttpClientBuilder httpBuilder,
        IHonuaClientOptions options,
        Action<HttpRetryStrategyOptions>? configureRetry)
    {
        // Emit OpenTelemetry traces and metrics for each logical SDK HTTP call.
        httpBuilder.AddHttpMessageHandler(() => new HonuaTelemetryHandler());

        // Normalize failures without an HTTP response so callers can use the documented
        // catch (HonuaException) boundary. Register this before the resilience pipeline
        // so it is the outer handler: transient failures remain visible to Polly for
        // retries, and the terminal failure is normalized for callers.
        httpBuilder.AddHttpMessageHandler(() => new HonuaTransportExceptionHandler());

        if (options.EnableRetry)
        {
            // 45% of Timeout by default: 45 seconds when Timeout is the default 100 seconds.
            // Polly's attempt timeout ends when headers arrive, and HttpClient.Timeout is
            // infinite while this pipeline is registered, so the same budget is applied to
            // the response content below.
            var attemptTimeout = HonuaResilienceTimeouts.AttemptTimeout(options.Timeout);
            httpBuilder.AddStandardResilienceHandler(resilience =>
            {
                resilience.TotalRequestTimeout.Timeout = HonuaResilienceTimeouts.TotalRequestTimeout(options.Timeout);
                resilience.AttemptTimeout.Timeout = attemptTimeout;
                resilience.CircuitBreaker.SamplingDuration = HonuaResilienceTimeouts.SamplingDuration(options.Timeout);
                resilience.CircuitBreaker.ShouldHandle = args => ValueTask.FromResult(
                    !IsExplicitlyNonRetryable(args.Outcome.Result)
                    && HttpClientResiliencePredicates.IsTransient(args.Outcome));
                // The SDK option counts the initial send, while Polly counts only
                // retries after that send. Convert the public total-attempt contract
                // to Polly's retry-count contract so REST and gRPC behave alike.
                resilience.Retry.MaxRetryAttempts = options.MaxRetryAttempts - 1;
                resilience.Retry.UseJitter = true;

                if (configureRetry is null)
                {
                    resilience.Retry.ShouldHandle = args => ValueTask.FromResult(
                        !IsExplicitlyNonRetryable(args.Outcome.Result)
                        && HttpClientResiliencePredicates.IsTransient(args.Outcome));
                    resilience.Retry.DisableForUnsafeHttpMethods();
                }
                else
                {
                    configureRetry(resilience.Retry);
                }
            });

            // Registered after the resilience handler so it runs inside each attempt,
            // closest to the transport. The deadline starts with the attempt and stays
            // with the response until the body is read or the response is disposed.
            httpBuilder.AddHttpMessageHandler(() => new HonuaAttemptResponseTimeoutHandler(attemptTimeout));
        }

        return httpBuilder;
    }

    internal static bool IsExplicitlyNonRetryable(HttpResponseMessage? response)
        => TryParseRetryableHeader(response) == false;

    internal static bool? TryParseRetryableHeader(HttpResponseMessage? response)
    {
        if (response is null)
        {
            return null;
        }

        var raw = (GetFirstHeaderValue(response, "Honua-Retryable")
            ?? GetFirstHeaderValue(response, "Honua-Error-Retryable"))?.Trim();
        if (string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase) ? false : null;
    }

    private static string? GetFirstHeaderValue(HttpResponseMessage response, string name)
    {
        if (!response.Headers.TryGetValues(name, out var values))
        {
            return null;
        }

        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private sealed class HonuaTelemetryHandler : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            long start = Stopwatch.GetTimestamp();
            using Activity? activity = StartHttpActivity(request);

            try
            {
                HttpResponseMessage response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
                RecordHttpResponse(start, activity, response);
                return response;
            }
            catch (Exception ex)
            {
                HonuaTelemetry.RecordRequestDuration(Stopwatch.GetElapsedTime(start).TotalSeconds, "http");
                if (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    string errorType = ex.GetType().Name;
                    HonuaTelemetry.RecordActivityError(activity, errorType, errorType);
                    HonuaTelemetry.RecordRequestError("http", errorType);
                }

                throw;
            }
        }

        private static Activity? StartHttpActivity(HttpRequestMessage request)
        {
            string method = request.Method.Method;
            Activity? activity = HonuaTelemetry.StartClientActivity($"honua.http {method}", "http");
            if (activity is not null)
            {
                activity.SetTag("http.request.method", method);
                if (!string.IsNullOrWhiteSpace(request.RequestUri?.Host))
                {
                    activity.SetTag("server.address", request.RequestUri.Host);
                }
            }

            return activity;
        }

        private static void RecordHttpResponse(long start, Activity? activity, HttpResponseMessage response)
        {
            int status = (int)response.StatusCode;
            string statusText = status.ToString(CultureInfo.InvariantCulture);
            activity?.SetTag("http.response.status_code", status);
            HonuaTelemetry.RecordRequestDuration(Stopwatch.GetElapsedTime(start).TotalSeconds, "http", statusText);

            if (status >= 400)
            {
                HonuaTelemetry.RecordActivityError(activity, statusText, response.ReasonPhrase);
                HonuaTelemetry.RecordRequestError("http", statusText, statusText);
            }
        }
    }

    private sealed class HonuaTransportExceptionHandler : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            try
            {
                return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (HonuaException)
            {
                throw;
            }
            catch (Exception ex) when (IsTransportFailure(ex, cancellationToken))
            {
                var status = ex is HttpRequestException { StatusCode: { } code } ? (int?)code : null;
                throw new HonuaTransportException(
                    $"REST request failed before receiving a response: {ex.Message}", ex, status);
            }
        }

        private static bool IsTransportFailure(Exception exception, CancellationToken cancellationToken)
            => exception is HttpRequestException
                || exception is TimeoutRejectedException
                || exception is TaskCanceledException && !cancellationToken.IsCancellationRequested;
    }

    /// <summary>
    /// Keeps <see cref="HonuaResilienceTimeouts.AttemptTimeout"/> in force for the
    /// response body. The standard resilience attempt timeout completes when the
    /// inner handler returns headers, and <see cref="HttpClient.Timeout"/> is
    /// infinite while retry is enabled, so neither of those budgets covers
    /// <c>LoadIntoBufferAsync</c> or a later streaming read.
    /// </summary>
    private sealed class HonuaAttemptResponseTimeoutHandler : DelegatingHandler
    {
        private readonly TimeSpan _attemptTimeout;

        public HonuaAttemptResponseTimeoutHandler(TimeSpan attemptTimeout)
            => _attemptTimeout = attemptTimeout;

        protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!ShouldEnforce(_attemptTimeout))
            {
                return base.Send(request, cancellationToken);
            }

            // Not a using: AttemptDeadlineContent keeps this source until the body
            // is finished. A using, or a finally that always disposes, would end
            // the attempt budget when Send returns.
            var deadline = new CancellationTokenSource(_attemptTimeout);
            try
            {
                return WithBodyDeadline(request, base.Send(request, cancellationToken), deadline);
            }
            catch
            {
                deadline.Dispose();
                throw;
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (!ShouldEnforce(_attemptTimeout))
            {
                return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }

            // Not a using: AttemptDeadlineContent keeps this source until the body
            // is finished. A using, or a finally that always disposes, would end
            // the attempt budget when SendAsync returns.
            var deadline = new CancellationTokenSource(_attemptTimeout);
            try
            {
                var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
                return WithBodyDeadline(request, response, deadline);
            }
            catch
            {
                deadline.Dispose();
                throw;
            }
        }

        private static HttpResponseMessage WithBodyDeadline(
            HttpRequestMessage request,
            HttpResponseMessage response,
            CancellationTokenSource deadline)
        {
            if (response.Content is null || IsBypassedStreamingResponse(request, response))
            {
                deadline.Dispose();
                return response;
            }

            try
            {
                response.Content = new AttemptDeadlineContent(response.Content, deadline);
                return response;
            }
            catch
            {
                response.Dispose();
                throw;
            }
        }

        private static bool IsBypassedStreamingResponse(HttpRequestMessage request, HttpResponseMessage response)
            => response.IsSuccessStatusCode
                && (IsEventStreamResponse(response) || ShouldBypassForRequest(request));

        private static bool ShouldBypassForRequest(HttpRequestMessage request)
            => request.Options.TryGetValue(BypassAttemptResponseTimeoutKey, out var bypass) && bypass;

        private static bool IsEventStreamResponse(HttpResponseMessage response)
            => string.Equals(
                response.Content?.Headers.ContentType?.MediaType,
                "text/event-stream",
                StringComparison.OrdinalIgnoreCase);

        private static bool ShouldEnforce(TimeSpan attemptTimeout)
            => attemptTimeout > TimeSpan.Zero && attemptTimeout != Timeout.InfiniteTimeSpan;
    }

    /// <summary>
    /// Response content whose reads observe the attempt deadline that started
    /// when the attempt's send began, including reads that happen after the
    /// resilience handler has already returned.
    /// </summary>
    private sealed class AttemptDeadlineContent : HttpContent
    {
        private readonly HttpContent _inner;
        private readonly CancellationTokenSource _deadline;
        private bool _disposed;

        public AttemptDeadlineContent(HttpContent inner, CancellationTokenSource deadline)
        {
            _inner = inner;
            _deadline = deadline;
            foreach (var header in inner.Headers)
            {
                Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
            => SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(
            Stream stream,
            TransportContext? context,
            CancellationToken cancellationToken)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _deadline.Token);
            await _inner.CopyToAsync(stream, context, linked.Token).ConfigureAwait(false);
        }

        protected override void SerializeToStream(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _deadline.Token);
            _inner.CopyTo(stream, context, linked.Token);
        }

        protected override bool TryComputeLength(out long length)
        {
            if (_inner.Headers.ContentLength is long contentLength)
            {
                length = contentLength;
                return true;
            }

            length = 0;
            return false;
        }

        protected override Stream CreateContentReadStream(CancellationToken cancellationToken)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _deadline.Token);
            return new AttemptDeadlineStream(_inner.ReadAsStream(linked.Token), _deadline.Token);
        }

        protected override async Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken)
        {
            // Custom content reached through PrimaryHttpMessageHandlerFactory can block
            // inside this call. The deadline is linked the same way as CopyToAsync;
            // later reads of the returned stream link it again.
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _deadline.Token);
            var innerStream = await _inner.ReadAsStreamAsync(linked.Token).ConfigureAwait(false);
            return new AttemptDeadlineStream(innerStream, _deadline.Token);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                base.Dispose(disposing);
                _inner.Dispose();
                _deadline.Dispose();
            }
        }
    }

    /// <summary>
    /// Stream wrapper that cancels reads when the attempt deadline elapses,
    /// even if the caller passes <see cref="CancellationToken.None"/>.
    /// </summary>
    private sealed class AttemptDeadlineStream : Stream
    {
        private readonly Stream _inner;
        private readonly CancellationToken _deadline;
        private bool _disposed;

        public AttemptDeadlineStream(Stream inner, CancellationToken deadline)
        {
            _inner = inner;
            _deadline = deadline;
        }

        public override bool CanRead => _inner.CanRead;

        public override bool CanSeek => _inner.CanSeek;

        public override bool CanWrite => false;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public override void Flush() => _inner.Flush();

        public override int Read(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            _deadline.ThrowIfCancellationRequested();
            using var registration = _deadline.Register(static state => ((Stream)state!).Dispose(), _inner);
            try
            {
                var read = _inner.Read(buffer);
                _deadline.ThrowIfCancellationRequested();
                return read;
            }
            catch (Exception) when (_deadline.IsCancellationRequested)
            {
                throw new OperationCanceledException(_deadline);
            }
        }

        public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => await ReadAsync(buffer.AsMemory(offset, count), cancellationToken).ConfigureAwait(false);

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _deadline);
            return await _inner.ReadAsync(buffer, linked.Token).ConfigureAwait(false);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            if (!_disposed)
            {
                _disposed = true;
                await _inner.DisposeAsync().ConfigureAwait(false);
            }

            await base.DisposeAsync().ConfigureAwait(false);
        }
    }
}

internal readonly record struct HonuaNamedHttpOptions<TOptions>(
    TOptions Snapshot,
    Action<HttpRetryStrategyOptions>? ConfigureRetry = null);
