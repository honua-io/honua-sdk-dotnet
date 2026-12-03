// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Features;

/// <summary>
/// Shared real-time feature stream contract implemented by stream-capable Honua clients.
/// </summary>
public interface IHonuaFeatureStreamClient
{
    /// <summary>
    /// Provider name for diagnostics and provider selection.
    /// </summary>
    string ProviderName { get; }

    /// <summary>
    /// Provider stream capabilities exposed by this client.
    /// </summary>
    FeatureStreamCapabilities StreamCapabilities { get; }

    /// <summary>
    /// Opens a stream connection and returns provider-neutral connection state.
    /// </summary>
    Task<FeatureStreamConnection> ConnectAsync(FeatureStreamConnectRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reopens a stream connection using the last known resume and sequence tokens.
    /// </summary>
    Task<FeatureStreamConnection> ReconnectAsync(FeatureStreamReconnectRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Subscribes to feature events and returns a normalized event stream.
    /// </summary>
    IAsyncEnumerable<FeatureStreamEvent> SubscribeAsync(FeatureStreamSubscribeRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Unsubscribes from a feature event subscription.
    /// </summary>
    Task UnsubscribeAsync(FeatureStreamUnsubscribeRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends or observes a provider heartbeat for an active stream connection.
    /// </summary>
    Task<FeatureStreamHeartbeat> HeartbeatAsync(FeatureStreamHeartbeatRequest request, CancellationToken cancellationToken = default);
}
