// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Streaming;

/// <summary>Real-time feature stream client over WebSocket implementing <see cref="IHonuaFeatureStreamClient"/>.</summary>
public sealed class HonuaFeatureStreamClient : IHonuaFeatureStreamClient, IAsyncDisposable, IDisposable
{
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
    private readonly ConcurrentDictionary<string, AttachedSubscription> _attached = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private readonly object _sessionGate = new();
    private FeatureStreamConnectionSession? _session;
    private FeatureStreamBackpressureOptions _backpressure = new();
    private TimeSpan? _heartbeatInterval;
    private string? _clientLabel;
    private int _lifecycleUsers;
    private bool _lifecycleLockDisposed;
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

    /// <summary>Opens a WebSocket feature stream connection. Events for its subscriptions are kept until SubscribeAsync is called with the same subscription ID.</summary>
    public async Task<FeatureStreamConnection> ConnectAsync(
        FeatureStreamConnectRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        _clientLabel = request.ClientId;
        _heartbeatInterval = request.HeartbeatInterval;
        _backpressure = request.Backpressure ?? new FeatureStreamBackpressureOptions();
        var session = await ReplaceSessionAsync(request.Subscriptions.Select(SubscriptionStart.From), cancellationToken).ConfigureAwait(false);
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
        var subscriptions = request.Subscriptions.Select(SubscriptionStart.From).Select(start => start with { Cursor = start.Cursor ?? resumeCursor });
        var session = await ReplaceSessionAsync(subscriptions, cancellationToken).ConfigureAwait(false);
        var connection = session.ToConnectionSnapshot();
        return connection with
        {
            ResumeToken = connection.ResumeToken ?? resumeCursor,
            LastSequenceNumber = connection.LastSequenceNumber ?? request.LastSequenceNumber,
        };
    }

    /// <summary>Streams the events of one subscription and resumes after a lost connection. An ID that was attached on connect continues that subscription.</summary>
    public async IAsyncEnumerable<FeatureStreamEvent> SubscribeAsync(
        FeatureStreamSubscribeRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.SubscriptionId);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var subscriptionId = request.SubscriptionId.Trim();
        _attached.TryRemove(subscriptionId, out var attached);
        var (subscription, lastResumeCursor) = attached?.Start ?? SubscriptionStart.From(request);
        var reconnectAttempt = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            var (session, buffer, fault) = attached is null
                ? await OpenSubscriptionAsync(new SubscriptionStart(subscription, lastResumeCursor), cancellationToken).ConfigureAwait(false)
                : (attached.Session, attached.Buffer, null);
            attached = null;
            if (fault is null)
            {
                var snapshotCursor = lastResumeCursor;
                lastResumeCursor ??= session!.StartResumeToken;
                using var registration = new SubscriptionRegistration(session!, subscriptionId, buffer!);
                await foreach (var step in buffer!.DrainAsync(cancellationToken).ConfigureAwait(false))
                {
                    if (step.Fault is not null)
                    {
                        fault = step.Fault;
                        break;
                    }

                    reconnectAttempt = ProvesTheStreamWorks(step.Event!) ? 0 : reconnectAttempt;
                    lastResumeCursor = AdvanceResumeCursor(step.Event!, IsSnapshotRow(step.Event!) ? snapshotCursor : lastResumeCursor);
                    yield return step.Event!;
                }
            }

            if (fault is null)
            {
                yield break;
            }

            reconnectAttempt = await HandleSubscribeFaultAsync(session, fault, reconnectAttempt, cancellationToken).ConfigureAwait(false);
            if (fault is HonuaFeatureStreamException { ErrorCode: FeatureStreamConnectionSession.ReplacedErrorCode } && AnotherReaderTookOver(subscriptionId))
            {
                yield break;
            }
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
        var subscriptionId = request.SubscriptionId.Trim();
        _attached.TryRemove(subscriptionId, out _);
        await session.UnsubscribeAsync(subscriptionId, cancellationToken).ConfigureAwait(false);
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
        if (!TryBeginDispose(out var session, out var lifecycleLockToDispose))
        {
            return;
        }

        if (session is not null)
        {
            await session.DisposeAsync().ConfigureAwait(false);
        }

        lifecycleLockToDispose?.Dispose();
    }

    /// <summary>Synchronously aborts any active WebSocket session and releases client resources.</summary>
    public void Dispose()
    {
        if (!TryBeginDispose(out var session, out var lifecycleLockToDispose))
        {
            return;
        }

        session?.Dispose();
        lifecycleLockToDispose?.Dispose();
    }

    private async Task<(FeatureStreamConnectionSession? Session, FeatureStreamSubscriptionBuffer? Buffer, Exception? Fault)> OpenSubscriptionAsync(
        SubscriptionStart start,
        CancellationToken cancellationToken)
    {
        var frame = FeatureStreamWireTranslator.ToSubscribeControlFrame(start.Request, start.Cursor);
        FeatureStreamConnectionSession session;
        try
        {
            session = await EnsureSessionAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HonuaFeatureStreamException or WebSocketException or IOException)
        {
            return (null, null, ex);
        }

        var subscriptionId = start.Request.SubscriptionId.Trim();
        var buffer = session.RegisterSubscription(subscriptionId, _backpressure);
        buffer.Position = new FeatureStreamPosition(start.Cursor, SequenceNumber: null);
        var fault = await TrySendControlFrameAsync(session, frame, cancellationToken).ConfigureAwait(false);
        if (fault is not null)
        {
            session.UnregisterLocalSubscription(subscriptionId, buffer);
            return (session, null, fault);
        }

        return (session, buffer, null);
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

    private Task<FeatureStreamConnectionSession> EnsureSessionAsync(CancellationToken cancellationToken)
    {
        var existing = _session;
        return existing is not null && existing.IsHealthy
            ? Task.FromResult(existing)
            : AcquireSessionAsync(cancellationToken);
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "Ownership transfers to _session when published; otherwise DisposeAsync is awaited.")]
    private async Task<FeatureStreamConnectionSession> ReplaceSessionAsync(
        IEnumerable<SubscriptionStart> subscriptions,
        CancellationToken cancellationToken)
    {
        EnterLifecycle();
        try
        {
            await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
                var session = await OpenNextSessionAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    await AttachSubscriptionsAsync(session, subscriptions, cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    if (!TryPublishSession(session))
                    {
                        await session.DisposeAsync().ConfigureAwait(false);
                    }

                    throw;
                }

                var published = TryPublishSession(session);
                if (!published)
                {
                    await session.DisposeAsync().ConfigureAwait(false);
                }

                ObjectDisposedException.ThrowIf(!published, this);
                return session;
            }
            finally
            {
                _lifecycleLock.Release();
            }
        }
        finally
        {
            ExitLifecycle();
        }
    }

    [SuppressMessage(
        "Reliability",
        "CA2000:Dispose objects before losing scope",
        Justification = "Ownership transfers to _session when published; otherwise DisposeAsync is awaited.")]
    private async Task<FeatureStreamConnectionSession> AcquireSessionAsync(CancellationToken cancellationToken)
    {
        EnterLifecycle();
        try
        {
            await _lifecycleLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
                if (_session is { IsHealthy: true } current)
                {
                    return current;
                }

                var session = await OpenNextSessionAsync(cancellationToken).ConfigureAwait(false);
                var published = TryPublishSession(session);
                if (!published)
                {
                    await session.DisposeAsync().ConfigureAwait(false);
                }

                ObjectDisposedException.ThrowIf(!published, this);
                return session;
            }
            finally
            {
                _lifecycleLock.Release();
            }
        }
        finally
        {
            ExitLifecycle();
        }
    }

    private bool TryBeginDispose(out FeatureStreamConnectionSession? session, out SemaphoreSlim? lifecycleLockToDispose)
    {
        lock (_sessionGate)
        {
            if (_disposed != 0)
            {
                session = null;
                lifecycleLockToDispose = null;
                return false;
            }

            Volatile.Write(ref _disposed, 1);
            session = _session;
            _session = null;
            if (_lifecycleUsers == 0 && !_lifecycleLockDisposed)
            {
                _lifecycleLockDisposed = true;
                lifecycleLockToDispose = _lifecycleLock;
            }
            else
            {
                lifecycleLockToDispose = null;
            }

            return true;
        }
    }

    private bool TryEnterLifecycle()
    {
        lock (_sessionGate)
        {
            if (_disposed != 0)
            {
                return false;
            }

            _lifecycleUsers++;
            return true;
        }
    }

    private void EnterLifecycle()
        => ObjectDisposedException.ThrowIf(!TryEnterLifecycle(), this);

    private void ExitLifecycle()
    {
        bool disposeLock;
        lock (_sessionGate)
        {
            _lifecycleUsers--;
            disposeLock = _disposed != 0 && _lifecycleUsers == 0 && !_lifecycleLockDisposed;
            if (disposeLock)
            {
                _lifecycleLockDisposed = true;
            }
        }

        if (disposeLock)
        {
            _lifecycleLock.Dispose();
        }
    }

    private bool TryPublishSession(FeatureStreamConnectionSession session)
    {
        lock (_sessionGate)
        {
            if (_disposed != 0)
            {
                return false;
            }

            _session = session;
            return true;
        }
    }

    private async Task<FeatureStreamConnectionSession> OpenNextSessionAsync(CancellationToken cancellationToken)
    {
        if (_session is { } previous)
        {
            _session = null;
            await previous.ReplaceAsync().ConfigureAwait(false);
        }

        return await ConnectAndHandshakeAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<FeatureStreamConnectionSession> ConnectAndHandshakeAsync(CancellationToken cancellationToken)
    {
        var headers = await FeatureStreamAuthResolver.ResolveHeadersAsync(_options, cancellationToken).ConfigureAwait(false);
        var wsUri = FeatureStreamWireTranslator.BuildWebSocketUri(_options.BaseAddress!, _clientLabel);
        using var connectCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        connectCts.CancelAfter(_options.Timeout);

        WebSocket? socket = null;
        try
        {
            socket = await _socketFactory(wsUri, headers, connectCts.Token).ConfigureAwait(false);
            var session = await FeatureStreamConnectionSession.OpenAsync(socket, _options, connectCts.Token).ConfigureAwait(false);
            session.StartHeartbeats(_heartbeatInterval);
            return session;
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

    private async Task AttachSubscriptionsAsync(
        FeatureStreamConnectionSession session,
        IEnumerable<SubscriptionStart> subscriptions,
        CancellationToken cancellationToken)
    {
        _attached.Clear();
        foreach (var start in subscriptions)
        {
            var frame = FeatureStreamWireTranslator.ToSubscribeControlFrame(start.Request, start.Cursor);
            var subscriptionId = start.Request.SubscriptionId.Trim();
            var buffer = session.RegisterSubscription(subscriptionId, _backpressure);
            buffer.Position = new FeatureStreamPosition(start.Cursor, SequenceNumber: null);
            try
            {
                await session.SendControlFrameAsync(frame, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                session.UnregisterLocalSubscription(subscriptionId, buffer);
                throw;
            }

            _attached[subscriptionId] = new AttachedSubscription(start, session, buffer);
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
            await Task.Delay(delay, _options.Clock, cancellationToken).ConfigureAwait(false);
        }

        if (session is not null)
        {
            await InvalidateSessionAsync(session).ConfigureAwait(false);
        }

        return attempt + 1;
    }

    private async Task InvalidateSessionAsync(FeatureStreamConnectionSession failedSession)
    {
        if (TryEnterLifecycle())
        {
            try
            {
                await _lifecycleLock.WaitAsync().ConfigureAwait(false);
                try
                {
                    lock (_sessionGate)
                    {
                        if (ReferenceEquals(_session, failedSession))
                        {
                            _session = null;
                        }
                    }
                }
                finally
                {
                    _lifecycleLock.Release();
                }
            }
            finally
            {
                ExitLifecycle();
            }
        }

        await failedSession.DisposeAsync().ConfigureAwait(false);
    }

    private bool AnotherReaderTookOver(string subscriptionId)
        => !_attached.TryRemove(subscriptionId, out _) && _session?.HasReader(subscriptionId) == true;

    private static bool ProvesTheStreamWorks(FeatureStreamEvent item)
        => item.Kind is not (FeatureStreamEventKind.Subscribed or FeatureStreamEventKind.Error);

    private static bool IsRetryableStreamFault(Exception fault)
        => fault switch
        {
            HonuaFeatureStreamException { ErrorCode: "message-too-large" or "unsupported-filter-language" or "unauthorized" or "buffer-overflow" } => false,
            HonuaFeatureStreamException or WebSocketException or IOException => true,
            _ => false,
        };

    // Until a snapshot is complete, only the cursor that started it brings the rows that are still missing.
    private static bool IsSnapshotRow(FeatureStreamEvent item)
        => item.Kind == FeatureStreamEventKind.Insert && !FeatureStreamPosition.Of(item).IsKnown;

    private static string? AdvanceResumeCursor(FeatureStreamEvent item, string? current)
        => !string.IsNullOrWhiteSpace(item.ResumeToken) ? item.ResumeToken : current;
}
