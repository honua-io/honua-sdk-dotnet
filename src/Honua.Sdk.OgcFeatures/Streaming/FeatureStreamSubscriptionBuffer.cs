// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Streaming.Exceptions;

namespace Honua.Sdk.OgcFeatures.Streaming;

// Holds the events of one subscription until its reader takes them, and accounts for every event it cannot hold.
internal sealed class FeatureStreamSubscriptionBuffer
{
    private readonly string _subscriptionId;
    private readonly FeatureStreamBackpressureMode _mode;
    private readonly int _capacity;
    private readonly Channel<FeatureStreamEvent> _channel;
    private readonly Lock _gate = new();
    private long _dropped;
    private bool _completed;

    public FeatureStreamSubscriptionBuffer(string subscriptionId, FeatureStreamBackpressureOptions backpressure)
    {
        _subscriptionId = subscriptionId;
        _mode = backpressure.Mode;
        _capacity = backpressure.Capacity > 0 ? backpressure.Capacity : FeatureStreamBackpressureOptions.DefaultCapacity;
        _channel = Channel.CreateBounded<FeatureStreamEvent>(_capacity);
    }

    public void Complete(Exception? error)
    {
        lock (_gate)
        {
            _completed = true;
            _channel.Writer.TryComplete(error);
        }
    }

    public ValueTask WriteAsync(FeatureStreamEvent item, CancellationToken cancellationToken)
    {
        if (_mode == FeatureStreamBackpressureMode.Wait)
        {
            return _channel.Writer.TryWrite(item) ? ValueTask.CompletedTask : WaitForRoomAsync(item, cancellationToken);
        }

        lock (_gate)
        {
            if (!_completed && !_channel.Writer.TryWrite(item) && item.Kind != FeatureStreamEventKind.Heartbeat)
            {
                HandleOverflow(item);
            }
        }

        return ValueTask.CompletedTask;
    }

    private void HandleOverflow(FeatureStreamEvent item)
    {
        switch (_mode)
        {
            case FeatureStreamBackpressureMode.DropOldest when _channel.Reader.TryRead(out var oldest):
                _dropped += oldest.Kind == FeatureStreamEventKind.Heartbeat ? 0 : 1;
                _channel.Writer.TryWrite(item);
                break;
            case FeatureStreamBackpressureMode.Reject:
                Complete(new HonuaFeatureStreamException(
                    $"The reader of subscription '{_subscriptionId}' fell behind and its buffer of {_capacity} events is full.",
                    "buffer-overflow")
                {
                    SubscriptionId = _subscriptionId,
                });
                break;
            default:
                _dropped++;
                break;
        }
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
                if (TakeNext() is { } item)
                {
                    return new SubscriptionDrainStep(item, null);
                }
            }

            return default;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new SubscriptionDrainStep(null, ex);
        }
    }

    private FeatureStreamEvent? TakeNext()
    {
        lock (_gate)
        {
            if (!_channel.Reader.TryRead(out var item))
            {
                return null;
            }

            var dropped = _dropped;
            _dropped = 0;
            return dropped == 0 ? item : item with { DroppedEventCount = dropped };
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
