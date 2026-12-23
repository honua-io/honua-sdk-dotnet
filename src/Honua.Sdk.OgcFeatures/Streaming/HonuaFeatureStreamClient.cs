// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Streaming;

/// <summary>Real-time feature stream client over WebSocket implementing <see cref="IHonuaFeatureStreamClient"/>.</summary>
public sealed class HonuaFeatureStreamClient : IHonuaFeatureStreamClient, IAsyncDisposable, IDisposable
{
    private enum SessionAcquireMode
    {
        ReuseIfHealthy,
        ReplaceExisting,
    }

    private static readonly FeatureStreamCapabilities DefaultCapabilities = new()
    {
        SupportsConnect = true,
        SupportsReconnect = true,
        SupportsHeartbeat = true,
        SupportsSubscribe = true,
        SupportsUnsubscribe = true,
        SupportsSequenceNumbers = true,
        SupportsResumeTokens = true,
        SupportsBackpressure = true,
        NativeSurface = "Honua Feature Stream WebSocket (/api/v1/streaming/features)",
    };

    private readonly HonuaFeatureStreamClientOptions _options;
    private readonly Func<Uri, IReadOnlyDictionary<string, string>, CancellationToken, Task<WebSocket>> _socketFactory;
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private FeatureStreamConnectionSession? _session;
    private FeatureStreamBackpressureOptions _backpressure = new();
    private string? _clientLabel;
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="HonuaFeatureStreamClient"/> class from DI options.</summary>
    public HonuaFeatureStreamClient(IOptions<HonuaFeatureStreamClientOptions> options)
        : this((options ?? throw new ArgumentNullException(nameof(options))).Value)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaFeatureStreamClient"/> class.</summary>
    public HonuaFeatureStreamClient(HonuaFeatureStreamClientOptions options)
        : this(options, FeatureStreamAuthResolver.ConnectClientWebSocketAsync)
    {
    }

    internal HonuaFeatureStreamClient(
        HonuaFeatureStreamClientOptions options,
        Func<Uri, IReadOnlyDictionary<string, string>, CancellationToken, Task<WebSocket>> socketFactory)
    {
        HonuaFeatureStreamClientOptions.Validate(options);
        ArgumentNullException.ThrowIfNull(socketFactory);
        _options = options;
        _socketFactory = socketFactory;
    }

    /// <summary>Provider name for diagnostics and provider selection.</summary>
    public string ProviderName => FeatureStreamWireTranslator.ProviderName;

    /// <summary>Stream capabilities exposed by this WebSocket client.</summary>
    public FeatureStreamCapabilities StreamCapabilities => DefaultCapabilities;

    /// <summary>Opens a WebSocket feature stream connection and returns connection state.</summary>
    public async Task<FeatureStreamConnection> ConnectAsync(
        FeatureStreamConnectRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        _clientLabel = request.ClientId;
        _backpressure = request.Backpressure ?? new FeatureStreamBackpressureOptions();
        var session = await AcquireSessionAsync(cursor: null, SessionAcquireMode.ReplaceExisting, cancellationToken).ConfigureAwait(false);
        await SendInitialSubscriptionsAsync(session, request.Subscriptions, cancellationToken).ConfigureAwait(false);
        return session.ToConnectionSnapshot();
    }

    /// <summary>Reopens the WebSocket stream using the supplied resume token or sequence number.</summary>
    public async Task<FeatureStreamConnection> ReconnectAsync(
        FeatureStreamReconnectRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ConnectionId);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        _backpressure = request.Backpressure ?? _backpressure;
        var resumeCursor = FeatureStreamWireTranslator.ResolveResumeCursor(request.ResumeToken, request.LastSequenceNumber);
        var session = await AcquireSessionAsync(resumeCursor, SessionAcquireMode.ReplaceExisting, cancellationToken).ConfigureAwait(false);
        await SendInitialSubscriptionsAsync(session, request.Subscriptions, cancellationToken).ConfigureAwait(false);
        return session.ToConnectionSnapshot() with
        {
            ResumeToken = session.LastResumeToken ?? resumeCursor,
            LastSequenceNumber = session.LastSequenceNumber ?? request.LastSequenceNumber,
        };
    }

    /// <summary>Subscribes to feature events and streams normalized envelopes with automatic cursor resume.</summary>
    public async IAsyncEnumerable<FeatureStreamEvent> SubscribeAsync(
        FeatureStreamSubscribeRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SubscriptionId);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var subscriptionId = request.SubscriptionId.Trim();
        var lastResumeCursor = FeatureStreamWireTranslator.ResolveResumeCursor(request.StartAfterSequenceToken, request.StartAfterSequenceNumber);
        var reconnectAttempt = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            var (session, reader, fault) = await OpenSubscriptionChannelAsync(request, lastResumeCursor, cancellationToken).ConfigureAwait(false);
            if (fault is null)
            {
                await foreach (var step in FeatureStreamSubscriptionRouter.DrainAsync(session!, subscriptionId, reader!, cancellationToken).ConfigureAwait(false))
                {
                    if (step.Fault is not null)
                    {
                        fault = step.Fault;
                        break;
                    }

                    reconnectAttempt = 0;
                    lastResumeCursor = AdvanceResumeCursor(step.Event!, lastResumeCursor);
                    yield return step.Event!;
                }
            }

            if (fault is null)
            {
                yield break;
            }

            reconnectAttempt = await HandleSubscribeFaultAsync(session, fault, reconnectAttempt, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Unsubscribes from an active feature event subscription on the current connection.</summary>
    public async Task UnsubscribeAsync(
        FeatureStreamUnsubscribeRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SubscriptionId);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var session = RequireHealthySession("No active feature stream connection is available to unsubscribe.", request.SubscriptionId);
        await session.UnsubscribeAsync(request.SubscriptionId.Trim(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Sends a heartbeat ping control frame and awaits the server acknowledgment.</summary>
    public async Task<FeatureStreamHeartbeat> HeartbeatAsync(
        FeatureStreamHeartbeatRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ConnectionId);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var session = RequireHealthySession("No active feature stream connection is available for heartbeat.", subscriptionId: null);
        return await session.PingAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Closes the active WebSocket session and releases client resources.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        var session = Interlocked.Exchange(ref _session, null);
        if (session is not null)
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }

        _lifecycleLock.Dispose();
    }

    /// <summary>Synchronously aborts any active WebSocket session and releases client resources.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Interlocked.Exchange(ref _session, null)?.Dispose();
        _lifecycleLock.Dispose();
    }

    private async Task<(FeatureStreamConnectionSession? Session, ChannelReader<FeatureStreamEvent>? Reader, Exception? Fault)> OpenSubscriptionChannelAsync(
        FeatureStreamSubscribeRequest request,
        string? resumeCursor,
        CancellationToken cancellationToken)
    {
        var frame = FeatureStreamWireTranslator.ToSubscribeControlFrame(request, resumeCursor);
        FeatureStreamConnectionSession session;
        try
        {
            session = await EnsureSessionAsync(resumeCursor, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HonuaFeatureStreamException or WebSocketException or IOException)
        {
            return (null, null, ex);
        }

        var subscriptionId = request.SubscriptionId.Trim();
        var reader = session.RegisterSubscription(subscriptionId, _backpressure);
        var fault = await TrySendControlFrameAsync(session, frame, cancellationToken).ConfigureAwait(false);
        if (fault is not null)
        {
            session.UnregisterLocalSubscription(subscriptionId);
            return (session, null, fault);
        }

        return (session, reader, null);
    }

    private FeatureStreamConnectionSession RequireHealthySession(string message, string? subscriptionId)
    {
        var session = _session;
        if (session is null || !session.IsHealthy)
        {
            throw new HonuaFeatureStreamException(message, "not-connected") { SubscriptionId = subscriptionId };
        }

        return session;
    }

    private Task<FeatureStreamConnectionSession> EnsureSessionAsync(
        string? resumeCursor,
        CancellationToken cancellationToken)
    {
        var existing = _session;
        return existing is not null && existing.IsHealthy
            ? Task.FromResult(existing)
            : AcquireSessionAsync(resumeCursor, SessionAcquireMode.ReuseIfHealthy, cancellationToken);
    }

    private async Task<FeatureStreamConnectionSession> AcquireSessionAsync(
        string? cursor,
        SessionAcquireMode mode,
        CancellationToken cancellationToken)
    {
        await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (mode == SessionAcquireMode.ReuseIfHealthy && _session is { IsHealthy: true } current)
            {
                return current;
            }

            if (_session is { } previous)
            {
                _session = null;
                await previous.DisposeAsync().ConfigureAwait(false);
            }

            var session = await ConnectAndHandshakeAsync(cursor, cancellationToken).ConfigureAwait(false);
            _session = session;
            return session;
        }
        finally
        {
            _lifecycleLock.Release();
        }
    }

    private async Task<FeatureStreamConnectionSession> ConnectAndHandshakeAsync(
        string? cursor,
        CancellationToken cancellationToken)
    {
        var headers = await FeatureStreamAuthResolver.ResolveHeadersAsync(_options, cancellationToken).ConfigureAwait(false);
        var wsUri = FeatureStreamWireTranslator.BuildWebSocketUri(_options.BaseAddress!, _clientLabel, cursor);
        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        connectCts.CancelAfter(_options.Timeout);

        WebSocket? socket = null;
        try
        {
            socket = await _socketFactory(wsUri, headers, connectCts.Token).ConfigureAwait(false);
            return await FeatureStreamConnectionSession.OpenAsync(socket, _options, connectCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            socket?.Dispose();
            throw new HonuaFeatureStreamException(
                $"The feature stream at '{HttpTransport.WithoutCredentials(wsUri, UriComponents.SchemeAndServer | UriComponents.Path)}' did not open within {RequestLimits.Format(_options.Timeout)}. " +
                $"The client option {nameof(_options.Timeout)} sets this limit.",
                "connect-timeout");
        }
        catch (Exception ex) when (ex is WebSocketException or IOException)
        {
            socket?.Dispose();
            throw new HonuaFeatureStreamException($"Failed to connect to feature stream: {ex.Message}", "connect-failed", ex);
        }
        catch
        {
            socket?.Dispose();
            throw;
        }
    }

    private static async Task SendInitialSubscriptionsAsync(
        FeatureStreamConnectionSession session,
        IReadOnlyList<FeatureStreamSubscribeRequest> subscriptions,
        CancellationToken cancellationToken)
    {
        foreach (var subscription in subscriptions)
        {
            var frame = FeatureStreamWireTranslator.ToSubscribeControlFrame(subscription, resumeCursorOverride: null);
            await session.SendControlFrameAsync(frame, cancellationToken).ConfigureAwait(false);
        }
    }

    private static async Task<Exception?> TrySendControlFrameAsync(
        FeatureStreamConnectionSession session,
        FeatureStreamControlFrame frame,
        CancellationToken cancellationToken)
    {
        try
        {
            await session.SendControlFrameAsync(frame, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception ex) when (ex is HonuaFeatureStreamException or WebSocketException or IOException)
        {
            return ex;
        }
    }

    private async Task<int> HandleSubscribeFaultAsync(
        FeatureStreamConnectionSession? session,
        Exception fault,
        int attempt,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested ||
            session?.IsFatalProtocolError == true ||
            !IsRetryableStreamFault(fault) ||
            !_options.AutoReconnect ||
            attempt >= _options.MaxReconnectAttempts)
        {
            throw fault;
        }

        var delay = _options.CalculateReconnectDelay(attempt);
        if (delay > TimeSpan.Zero)
        {
            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }

        if (session is not null)
        {
            await InvalidateSessionAsync(session).ConfigureAwait(false);
        }

        return attempt + 1;
    }

    private async Task InvalidateSessionAsync(FeatureStreamConnectionSession failedSession)
    {
        await _lifecycleLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (ReferenceEquals(_session, failedSession))
            {
                _session = null;
            }
        }
        finally
        {
            _lifecycleLock.Release();
        }

        await failedSession.DisposeAsync().ConfigureAwait(false);
    }

    private static bool IsRetryableStreamFault(Exception fault)
        => fault switch
        {
            HonuaFeatureStreamException { ErrorCode: "message-too-large" or "unsupported-filter-language" or "unauthorized" } => false,
            HonuaFeatureStreamException or WebSocketException or IOException => true,
            _ => false,
        };

    private static string? AdvanceResumeCursor(FeatureStreamEvent item, string? current)
        => !string.IsNullOrWhiteSpace(item.ResumeToken) ? item.ResumeToken : current;
}
