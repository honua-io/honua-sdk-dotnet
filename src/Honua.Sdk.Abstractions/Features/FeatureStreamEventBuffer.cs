// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Honua.Sdk.Abstractions.Features;

/// <summary>
/// Outcome returned when a feature stream event is written to a bounded buffer.
/// </summary>
public enum FeatureStreamBufferWriteDecision
{
    /// <summary>The event was accepted into the buffer.</summary>
    Accepted = 0,

    /// <summary>The event was rejected by sequence tracking as a duplicate.</summary>
    DuplicateSequence = 1,

    /// <summary>The event was rejected by sequence tracking as stale.</summary>
    StaleSequence = 2,

    /// <summary>The buffer was full and the configured policy rejects incoming events.</summary>
    BackpressureRejected = 3,

    /// <summary>The buffer was full and the configured policy dropped the incoming event.</summary>
    DroppedNewest = 4,

    /// <summary>The buffer has been completed and does not accept new events.</summary>
    Completed = 5
}

/// <summary>
/// Result from writing a feature stream event to a bounded buffer.
/// </summary>
public sealed record FeatureStreamBufferWriteResult
{
    /// <summary>Write decision.</summary>
    public required FeatureStreamBufferWriteDecision Decision { get; init; }

    /// <summary>Whether the incoming event was accepted into the buffer.</summary>
    public bool Accepted => Decision == FeatureStreamBufferWriteDecision.Accepted;

    /// <summary>Whether an older buffered event was dropped to accept the incoming event.</summary>
    public bool DroppedOldest { get; init; }

    /// <summary>Sequence processing result, when a processor was configured.</summary>
    public FeatureStreamEventProcessResult? SequenceResult { get; init; }
}

/// <summary>
/// Browser-safe bounded buffer for normalized feature stream events.
/// </summary>
[SuppressMessage(
    "Usage",
    "CA2213:Disposable fields should be disposed",
    Justification = "Readers still use the semaphores after Dispose, and a semaphore whose wait handle was never requested holds no resource.")]
public sealed class FeatureStreamEventBuffer : IDisposable
{
    private readonly FeatureStreamBackpressureOptions _options;
    private readonly FeatureStreamEventProcessor? _processor;
    private readonly Queue<FeatureStreamEvent> _queue = new();
    private readonly SemaphoreSlim _items = new(0);
    private readonly SemaphoreSlim _space;
    private readonly SemaphoreSlim _writerTurn = new(1);
    private readonly object _gate = new();
    private int _waitingWriters;
    private bool _completed;

    /// <summary>
    /// Initializes a new instance of the <see cref="FeatureStreamEventBuffer"/> class.
    /// </summary>
    public FeatureStreamEventBuffer(
        FeatureStreamBackpressureOptions? options = null,
        FeatureStreamEventProcessor? processor = null)
    {
        _options = NormalizeOptions(options);
        _processor = processor;

        // No maximum count: completion uses a baton-passing _space.Release() to wake parked
        // writers, which can transiently leave the available-slot count above capacity. A bounded
        // semaphore would throw SemaphoreFullException; capacity is still enforced by the queue
        // and the matched acquire/release accounting on the write/dequeue paths.
        _space = new SemaphoreSlim(_options.Capacity);
    }

    /// <summary>
    /// Attempts to write an event without waiting for buffer capacity.
    /// </summary>
    public FeatureStreamBufferWriteResult TryWrite(FeatureStreamEvent featureEvent)
    {
        ArgumentNullException.ThrowIfNull(featureEvent);

        lock (_gate)
        {
            // The sequence is recorded only when the event is stored, so a refused event can be written again.
            var preview = _processor?.Preview(featureEvent);
            if (preview is { Accepted: false })
            {
                return SequenceRejected(preview);
            }

            if (_completed)
            {
                return Refused(FeatureStreamBufferWriteDecision.Completed, preview);
            }

            // In Wait mode the _space semaphore is the single source of truth for capacity:
            // a non-blocking acquire both tests for free space and reserves it atomically,
            // and every acquire is matched by a _space.Release() when the event is dequeued.
            if (_options.Mode == FeatureStreamBackpressureMode.Wait)
            {
                // An event that already waits goes first, or its own sequence would become stale.
                return _waitingWriters == 0 && _space.Wait(0)
                    ? StoreInReservedSpace(featureEvent)
                    : Refused(FeatureStreamBufferWriteDecision.BackpressureRejected, preview);
            }

            if (_queue.Count < _options.Capacity || _options.Mode == FeatureStreamBackpressureMode.DropOldest)
            {
                return Store(featureEvent);
            }

            return Refused(
                _options.Mode == FeatureStreamBackpressureMode.DropNewest
                    ? FeatureStreamBufferWriteDecision.DroppedNewest
                    : FeatureStreamBufferWriteDecision.BackpressureRejected,
                preview);
        }
    }

    /// <summary>
    /// Writes an event, waiting for capacity when the mode is <see cref="FeatureStreamBackpressureMode.Wait"/>.
    /// </summary>
    public async ValueTask<FeatureStreamBufferWriteResult> WriteAsync(
        FeatureStreamEvent featureEvent,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(featureEvent);

        if (_options.Mode != FeatureStreamBackpressureMode.Wait)
        {
            return TryWrite(featureEvent);
        }

        cancellationToken.ThrowIfCancellationRequested();

        lock (_gate)
        {
            if (_waitingWriters == 0)
            {
                var written = TryWrite(featureEvent);
                if (written.Decision != FeatureStreamBufferWriteDecision.BackpressureRejected)
                {
                    return written;
                }
            }

            _waitingWriters++;
        }

        return await WriteWhenSpaceIsFreeAsync(featureEvent, cancellationToken).ConfigureAwait(false);
    }

    private async Task<FeatureStreamBufferWriteResult> WriteWhenSpaceIsFreeAsync(
        FeatureStreamEvent featureEvent,
        CancellationToken cancellationToken)
    {
        try
        {
            await _writerTurn.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            StopWaiting();
            throw;
        }

        try
        {
            await _space.WaitAsync(cancellationToken).ConfigureAwait(false);
            lock (_gate)
            {
                _waitingWriters--;
                if (!_completed)
                {
                    return StoreInReservedSpace(featureEvent);
                }

                // This is a completion wakeup, not free space: pass it on so every waiting writer ends.
                _space.Release();
                return Refused(FeatureStreamBufferWriteDecision.Completed, _processor?.Preview(featureEvent));
            }
        }
        catch (OperationCanceledException)
        {
            StopWaiting();
            throw;
        }
        finally
        {
            _writerTurn.Release();
        }
    }

    private void StopWaiting()
    {
        lock (_gate)
        {
            _waitingWriters--;
        }
    }

    /// <summary>
    /// Reads buffered events until the buffer is completed or cancellation is requested.
    /// </summary>
    public async IAsyncEnumerable<FeatureStreamEvent> ReadAllAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        while (true)
        {
            await _items.WaitAsync(cancellationToken).ConfigureAwait(false);

            FeatureStreamEvent? featureEvent = null;
            var shouldStop = false;
            lock (_gate)
            {
                if (_queue.Count == 0)
                {
                    shouldStop = _completed;
                }
                else
                {
                    featureEvent = _queue.Dequeue();
                    if (_options.Mode == FeatureStreamBackpressureMode.Wait)
                    {
                        _space.Release();
                    }

                    if (_completed && _queue.Count == 0)
                    {
                        // Wakes the other readers now, because this one may stop reading after the event.
                        _items.Release();
                    }
                }
            }

            if (shouldStop)
            {
                // Completed with an empty queue. Complete() only released _items once, so a
                // single reader was woken. Pass the wakeup on to the next blocked reader before
                // exiting so every concurrent reader drains rather than hanging on a lost wakeup.
                _items.Release();
                yield break;
            }

            if (featureEvent is null)
            {
                continue;
            }

            yield return featureEvent;
        }
    }

    /// <summary>
    /// Completes the buffer and wakes pending readers and writers.
    /// </summary>
    /// <remarks>
    /// When the queue is empty a single reader wakeup is released; that reader observes
    /// completion and passes the wakeup on to the next blocked reader (baton passing) so
    /// all blocked readers drain. A writer parked in <see cref="FeatureStreamBackpressureMode.Wait"/>
    /// mode is woken by releasing <c>_space</c>; it then observes completion under the gate and
    /// returns <see cref="FeatureStreamBufferWriteDecision.Completed"/> instead of faulting.
    /// </remarks>
    public void Complete()
    {
        lock (_gate)
        {
            if (_completed)
            {
                return;
            }

            _completed = true;

            // Wake one reader when nothing is queued; it baton-passes the wakeup to peers.
            if (_queue.Count == 0)
            {
                _items.Release();
            }

            // Wake a writer parked on _space.WaitAsync so it observes completion.
            // The woken writer re-checks _completed under the gate and releases _space again,
            // which keeps the wakeup propagating to any further parked writers without
            // permanently inflating the capacity count.
            if (_options.Mode == FeatureStreamBackpressureMode.Wait)
            {
                _space.Release();
            }
        }
    }

    /// <summary>
    /// Completes the buffer. Readers receive the events already buffered and then end.
    /// </summary>
    public void Dispose() => Complete();

    private FeatureStreamBufferWriteResult StoreInReservedSpace(FeatureStreamEvent featureEvent)
    {
        var result = Store(featureEvent);
        if (!result.Accepted)
        {
            _space.Release();
        }

        return result;
    }

    private FeatureStreamBufferWriteResult Store(FeatureStreamEvent featureEvent)
    {
        var sequenceResult = _processor?.Process(featureEvent);
        if (sequenceResult is { Accepted: false })
        {
            return SequenceRejected(sequenceResult);
        }

        var dropsOldest = _queue.Count >= _options.Capacity;
        if (dropsOldest)
        {
            _queue.Dequeue();
        }
        else
        {
            _items.Release();
        }

        _queue.Enqueue(featureEvent);
        return new FeatureStreamBufferWriteResult
        {
            Decision = FeatureStreamBufferWriteDecision.Accepted,
            DroppedOldest = dropsOldest,
            SequenceResult = sequenceResult
        };
    }

    private static FeatureStreamBufferWriteResult Refused(
        FeatureStreamBufferWriteDecision decision, FeatureStreamEventProcessResult? sequenceResult)
        => new() { Decision = decision, SequenceResult = sequenceResult };

    private static FeatureStreamBufferWriteResult SequenceRejected(FeatureStreamEventProcessResult sequenceResult)
        => new()
        {
            Decision = sequenceResult.Decision == FeatureStreamEventDecision.DuplicateSequence
                ? FeatureStreamBufferWriteDecision.DuplicateSequence
                : FeatureStreamBufferWriteDecision.StaleSequence,
            SequenceResult = sequenceResult
        };

    private static FeatureStreamBackpressureOptions NormalizeOptions(FeatureStreamBackpressureOptions? options)
    {
        var normalized = options ?? new FeatureStreamBackpressureOptions();
        if (normalized.Capacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(options), "Feature stream buffer capacity must be greater than zero.");
        }

        return normalized;
    }
}
