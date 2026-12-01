// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.OgcFeatures.Streaming;

internal readonly record struct SubscriptionDrainStep(FeatureStreamEvent? Event, Exception? Fault);

internal sealed class FeatureStreamSubscriptionRouter
{
    private readonly ConcurrentDictionary<string, Channel<FeatureStreamEvent>> _subscriptions = new(StringComparer.Ordinal);

    public ChannelReader<FeatureStreamEvent> Register(
        string subscriptionId,
        FeatureStreamBackpressureOptions backpressure,
        Exception? terminalError)
    {
        var capacity = backpressure.Capacity > 0
            ? backpressure.Capacity
            : FeatureStreamBackpressureOptions.DefaultCapacity;

        var fullMode = backpressure.Mode switch
        {
            FeatureStreamBackpressureMode.DropOldest => BoundedChannelFullMode.DropOldest,
            FeatureStreamBackpressureMode.DropNewest or FeatureStreamBackpressureMode.Reject => BoundedChannelFullMode.DropWrite,
            _ => BoundedChannelFullMode.Wait,
        };

        var channel = Channel.CreateBounded<FeatureStreamEvent>(new BoundedChannelOptions(capacity)
        {
            FullMode = fullMode,
            SingleReader = true,
            SingleWriter = false,
        });

        if (_subscriptions.TryRemove(subscriptionId, out var existing))
        {
            existing.Writer.TryComplete();
        }

        _subscriptions[subscriptionId] = channel;
        if (terminalError is not null)
        {
            channel.Writer.TryComplete(terminalError);
        }

        return channel.Reader;
    }

    public void Unregister(string subscriptionId)
    {
        if (_subscriptions.TryRemove(subscriptionId, out var channel))
        {
            channel.Writer.TryComplete();
        }
    }

    public async Task RouteAsync(FeatureStreamEvent item, CancellationToken cancellationToken)
    {
        if (_subscriptions.TryGetValue(item.SubscriptionId, out var target))
        {
            await WriteAsync(target, item, cancellationToken).ConfigureAwait(false);
            return;
        }

        if (string.Equals(item.SubscriptionId, FeatureStreamWireTranslator.DefaultSubscriptionId, StringComparison.Ordinal))
        {
            foreach (var (_, channel) in _subscriptions)
            {
                await WriteAsync(channel, item, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    public void CompleteAll(Exception? error)
    {
        foreach (var (key, _) in _subscriptions)
        {
            if (_subscriptions.TryRemove(key, out var channel))
            {
                channel.Writer.TryComplete(error);
            }
        }
    }

    public static async IAsyncEnumerable<SubscriptionDrainStep> DrainAsync(
        FeatureStreamConnectionSession session,
        string subscriptionId,
        ChannelReader<FeatureStreamEvent> reader,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var enumerator = reader.ReadAllAsync(cancellationToken).GetAsyncEnumerator(cancellationToken);
        try
        {
            while (true)
            {
                var step = await MoveNextSafeAsync(enumerator).ConfigureAwait(false);
                if (step.Fault is not null)
                {
                    yield return step;
                    yield break;
                }

                if (step.Event is null)
                {
                    yield break;
                }

                yield return step;
            }
        }
        finally
        {
            await enumerator.DisposeAsync().ConfigureAwait(false);
            session.UnregisterLocalSubscription(subscriptionId);
        }
    }

    private static async Task<SubscriptionDrainStep> MoveNextSafeAsync(IAsyncEnumerator<FeatureStreamEvent> enumerator)
    {
        try
        {
            var hasNext = await enumerator.MoveNextAsync().ConfigureAwait(false);
            return hasNext ? new SubscriptionDrainStep(enumerator.Current, null) : default;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new SubscriptionDrainStep(null, ex);
        }
    }

    private static async Task WriteAsync(
        Channel<FeatureStreamEvent> channel,
        FeatureStreamEvent item,
        CancellationToken cancellationToken)
    {
        if (channel.Writer.TryWrite(item))
        {
            return;
        }

        try
        {
            await channel.Writer.WriteAsync(item, cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            // Subscription already unregistered.
        }
    }
}
