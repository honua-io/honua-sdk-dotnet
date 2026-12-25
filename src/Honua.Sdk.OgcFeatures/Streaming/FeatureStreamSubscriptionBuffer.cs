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
    private readonly FeatureStreamReadProgress _progress;
    private readonly FeatureStreamBackpressureMode _mode;
    private readonly int _capacity;
    private readonly Channel<FeatureStreamEvent> _channel;
    private readonly Lock _gate = new();
    private long _dropped;
    private int _bufferedHeartbeats;
    private volatile bool _completed;

    public FeatureStreamSubscriptionBuffer(
        string subscriptionId, FeatureStreamBackpressureOptions backpressure, FeatureStreamReadProgress progress)
    {
        SubscriptionId = subscriptionId;
        _progress = progress;
        _mode = backpressure.Mode;
        _capacity = backpressure.Capacity > 0 ? backpressure.Capacity : FeatureStreamBackpressureOptions.DefaultCapacity;
        _channel = Channel.CreateBounded<FeatureStreamEvent>(_capacity);
    }

    public string SubscriptionId { get; }

    public bool IsCompleted => _completed;

    public bool IsReleased { get; set; }

    // The place where the subscription starts, and then the last event that its reader has taken.
    public FeatureStreamPosition Position { get; set; }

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
        lock (_gate)
        {
            if (_completed || TryBuffer(item) || item.Kind == FeatureStreamEventKind.Heartbeat)
            {
                return ValueTask.CompletedTask;
            }

            if (_mode != FeatureStreamBackpressureMode.Wait)
            {
                HandleOverflow(item);
                return ValueTask.CompletedTask;
            }
        }

        return WaitForRoomAsync(item, cancellationToken);
    }

    // Heartbeats use only the room that events leave.
    private bool TryBuffer(FeatureStreamEvent item)
    {
        if (!_channel.Writer.TryWrite(item) && (item.Kind == FeatureStreamEventKind.Heartbeat || !TryReplaceHeartbeats(item)))
        {
            return false;
        }

        _bufferedHeartbeats += item.Kind == FeatureStreamEventKind.Heartbeat ? 1 : 0;
        return true;
    }

    private bool TryReplaceHeartbeats(FeatureStreamEvent item)
    {
        if (_bufferedHeartbeats == 0)
        {
            return false;
        }

        for (var remaining = _channel.Reader.Count; remaining > 0 && _channel.Reader.TryRead(out var buffered); remaining--)
        {
            if (buffered.Kind != FeatureStreamEventKind.Heartbeat)
            {
                _channel.Writer.TryWrite(buffered);
            }
        }

        _bufferedHeartbeats = 0;
        return _channel.Writer.TryWrite(item);
    }

    private void HandleOverflow(FeatureStreamEvent item)
    {
        switch (_mode)
        {
            case FeatureStreamBackpressureMode.Reject:
                Complete(new HonuaFeatureStreamException(
                    $"The reader of subscription '{SubscriptionId}' fell behind and its buffer of {_capacity} events is full.",
                    "buffer-overflow")
                {
                    SubscriptionId = SubscriptionId,
                });
                break;
            case FeatureStreamBackpressureMode.DropOldest:
                if (_channel.Reader.TryRead(out var oldest))
                {
                    _progress.Take(oldest);
                }

                _channel.Writer.TryWrite(item);
                _dropped++;
                break;
            default:
                _progress.Take(item);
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

            _progress.Take(item);
            _bufferedHeartbeats -= item.Kind == FeatureStreamEventKind.Heartbeat ? 1 : 0;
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
