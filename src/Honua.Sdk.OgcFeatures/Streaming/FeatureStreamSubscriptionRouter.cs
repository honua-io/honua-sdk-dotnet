// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.OgcFeatures.Streaming;

internal sealed class FeatureStreamSubscriptionRouter(FeatureStreamReadProgress progress)
{
    private readonly ConcurrentDictionary<string, FeatureStreamSubscriptionBuffer> _subscriptions = new(StringComparer.Ordinal);

    public FeatureStreamSubscriptionBuffer Register(string subscriptionId, FeatureStreamBackpressureOptions backpressure)
    {
        var buffer = new FeatureStreamSubscriptionBuffer(subscriptionId, backpressure, progress);
        Unregister(subscriptionId);
        _subscriptions[subscriptionId] = buffer;
        return buffer;
    }

    public bool Contains(string subscriptionId) => _subscriptions.ContainsKey(subscriptionId);

    public void Unregister(string subscriptionId)
    {
        if (_subscriptions.TryRemove(subscriptionId, out var buffer))
        {
            buffer.Complete(error: null);
        }

        progress.Release(subscriptionId, buffer);
    }

    // The events that this reader leaves behind still hold the position back, because a new reader may ask for them.
    public void Unregister(string subscriptionId, FeatureStreamSubscriptionBuffer buffer)
    {
        _subscriptions.TryRemove(KeyValuePair.Create(subscriptionId, buffer));
        buffer.Complete(error: null);
    }

    public async Task RouteAsync(FeatureStreamEvent item, CancellationToken cancellationToken)
    {
        if (_subscriptions.TryGetValue(item.SubscriptionId, out var target))
        {
            await target.WriteAsync(item, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (IsAboutTheConnection(item))
        {
            foreach (var (_, buffer) in _subscriptions)
            {
                await buffer.WriteAsync(item, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    public void RecordReceipt(FeatureStreamEvent item)
    {
        if (IsAboutTheConnection(item))
        {
            progress.Receive(item, reader: null);
        }
        else if (_subscriptions.TryGetValue(item.SubscriptionId, out var target) && !target.IsCompleted)
        {
            progress.Receive(item, target);
        }
    }

    // The server gives an administrator connection its own "default" subscription to every layer, which no caller asked for.
    private static bool IsAboutTheConnection(FeatureStreamEvent item)
        => item is
        {
            SubscriptionId: FeatureStreamWireTranslator.DefaultSubscriptionId,
            Kind: FeatureStreamEventKind.Heartbeat or FeatureStreamEventKind.Error,
        };

    public void CompleteAll(Exception? error)
    {
        foreach (var (key, _) in _subscriptions)
        {
            if (_subscriptions.TryRemove(key, out var buffer))
            {
                buffer.Complete(error);
            }
        }
    }
}
