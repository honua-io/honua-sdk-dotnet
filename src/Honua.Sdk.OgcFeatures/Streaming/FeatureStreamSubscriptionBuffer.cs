// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;

namespace Honua.Sdk.OgcFeatures.Streaming;

/// Holds the events of one subscription until its reader takes them, and accounts for every event it cannot hold.
internal sealed class FeatureStreamSubscriptionBuffer
{
    private readonly string _subscriptionId;
    private readonly FeatureStreamBackpressureMode _mode;
    private readonly int _capacity;
    private readonly Channel<FeatureStreamEvent> _channel;
    private long _dropped;

    public FeatureStreamSubscriptionBuffer(string subscriptionId, FeatureStreamBackpressureOptions backpressure)
    {
        _subscriptionId = subscriptionId;
        _mode = backpressure.Mode;
        _capacity = backpressure.Capacity > 0 ? backpressure.Capacity : FeatureStreamBackpressureOptions.DefaultCapacity;
        var options = new BoundedChannelOptions(_capacity)
        {
            FullMode = _mode switch
            {
                FeatureStreamBackpressureMode.DropOldest => BoundedChannelFullMode.DropOldest,
                FeatureStreamBackpressureMode.DropNewest => BoundedChannelFullMode.DropWrite,
                _ => BoundedChannelFullMode.Wait,
            },
            SingleReader = true,
            SingleWriter = false,
        };
        _channel = Channel.CreateBounded<FeatureStreamEvent>(options, _ => Interlocked.Increment(ref _dropped));
    }

    public void Complete(Exception? error) => _channel.Writer.TryComplete(error);

    public ValueTask WriteAsync(FeatureStreamEvent item, CancellationToken cancellationToken)
    {
        var isExpendable = item.Kind == FeatureStreamEventKind.Heartbeat && _mode != FeatureStreamBackpressureMode.Wait;
        if ((isExpendable && _channel.Reader.Count >= _capacity) || _channel.Writer.TryWrite(item))
        {
            return ValueTask.CompletedTask;
        }

        if (_mode == FeatureStreamBackpressureMode.Reject)
        {
            Complete(new HonuaFeatureStreamException(
                $"The reader of subscription '{_subscriptionId}' fell behind and its buffer of {_capacity} events is full.",
                "buffer-overflow")
            {
                SubscriptionId = _subscriptionId,
            });
            return ValueTask.CompletedTask;
        }

        return WaitForRoomAsync(item, cancellationToken);
    }

    public async IAsyncEnumerable<SubscriptionDrainStep> DrainAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (true)
        {
            var step = await ReadNextAsync(cancellationToken).ConfigureAwait(false);
            if (step is { Event: null, Fault: null })
            {
                yield break;
            }

            yield return step;
            if (step.Fault is not null)
            {
                yield break;
            }
        }
    }

    private async Task<SubscriptionDrainStep> ReadNextAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (await _channel.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                if (_channel.Reader.TryRead(out var item))
                {
                    return new SubscriptionDrainStep(item with { DroppedEventCount = Interlocked.Exchange(ref _dropped, 0) }, null);
                }
            }

            return default;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new SubscriptionDrainStep(null, ex);
        }
    }

    private async ValueTask WaitForRoomAsync(FeatureStreamEvent item, CancellationToken cancellationToken)
    {
        try
        {
            await _channel.Writer.WriteAsync(item, cancellationToken).ConfigureAwait(false);
        }
        catch (ChannelClosedException)
        {
            // The subscription has ended, so nobody waits for this event.
        }
    }
}

internal readonly record struct SubscriptionDrainStep(FeatureStreamEvent? Event, Exception? Fault);
