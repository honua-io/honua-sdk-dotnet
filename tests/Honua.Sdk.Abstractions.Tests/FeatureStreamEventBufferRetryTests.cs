// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.Abstractions.Tests;

public sealed class FeatureStreamEventBufferRetryTests : IDisposable
{
    private readonly CancellationTokenSource _failFast = new(TimeSpan.FromSeconds(10));

    public void Dispose() => _failFast.Dispose();

    [Theory]
    [InlineData(FeatureStreamBackpressureMode.Reject, FeatureStreamBufferWriteDecision.BackpressureRejected)]
    [InlineData(FeatureStreamBackpressureMode.Wait, FeatureStreamBufferWriteDecision.BackpressureRejected)]
    [InlineData(FeatureStreamBackpressureMode.DropNewest, FeatureStreamBufferWriteDecision.DroppedNewest)]
    public async Task TryWrite_EventRefusedByAFullBuffer_IsDeliveredWhenItIsWrittenAgain(
        FeatureStreamBackpressureMode mode, FeatureStreamBufferWriteDecision refusal)
    {
        using var buffer = SequencedBuffer(mode);

        Assert.True(buffer.TryWrite(Event(1)).Accepted);
        Assert.Equal(refusal, buffer.TryWrite(Event(2)).Decision);
        Assert.Equal(1, await ReadOneAsync(buffer));
        Assert.Equal(FeatureStreamBufferWriteDecision.Accepted, buffer.TryWrite(Event(2)).Decision);
        Assert.Equal(2, await ReadOneAsync(buffer));
        Assert.Equal(FeatureStreamBufferWriteDecision.DuplicateSequence, buffer.TryWrite(Event(2)).Decision);
    }

    [Fact]
    public async Task WriteAsync_EventCancelledWhileWaiting_IsDeliveredWhenItIsWrittenAgain()
    {
        using var buffer = SequencedBuffer(FeatureStreamBackpressureMode.Wait);
        using var cancellation = new CancellationTokenSource();
        Assert.True((await buffer.WriteAsync(Event(1))).Accepted);
        var waiting = buffer.WriteAsync(Event(2), cancellation.Token);
        await cancellation.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waiting);

        Assert.Equal(1, await ReadOneAsync(buffer));
        Assert.Equal(FeatureStreamBufferWriteDecision.Accepted, (await buffer.WriteAsync(Event(2))).Decision);
        Assert.Equal(2, await ReadOneAsync(buffer));
    }

    [Fact]
    public async Task WriteAsync_SeveralWaitingEvents_AreDeliveredInTheOrderTheyWereWritten()
    {
        using var buffer = SequencedBuffer(FeatureStreamBackpressureMode.Wait);
        var writes = Enumerable.Range(1, 200).Select(sequence => buffer.WriteAsync(Event(sequence)).AsTask()).ToList();

        var received = new List<long>();
        await foreach (var featureEvent in buffer.ReadAllAsync(_failFast.Token))
        {
            received.Add(featureEvent.SequenceNumber!.Value);
            if (received.Count == writes.Count)
            {
                break;
            }
        }

        Assert.Equal(Enumerable.Range(1, 200).Select(sequence => (long)sequence), received);
        Assert.All(await Task.WhenAll(writes), result => Assert.True(result.Accepted));
    }

    [Fact]
    public async Task WriteAsync_WithACancelledToken_StoresNothing()
    {
        using var buffer = SequencedBuffer(FeatureStreamBackpressureMode.Wait);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await buffer.WriteAsync(Event(1), new CancellationToken(canceled: true)));

        Assert.True(buffer.TryWrite(Event(1)).Accepted);
    }

    [Fact]
    public async Task TryWrite_WhileAnEarlierEventWaits_DoesNotOvertakeIt()
    {
        for (var attempt = 0; attempt < 200; attempt++)
        {
            using var buffer = new FeatureStreamEventBuffer(new FeatureStreamBackpressureOptions { Capacity = 2 }, new FeatureStreamEventProcessor());
            Assert.True(buffer.TryWrite(Event(1)).Accepted);
            Assert.True(buffer.TryWrite(Event(2)).Accepted);
            var waiting = buffer.WriteAsync(Event(3)).AsTask();
            await ReadOneAsync(buffer);
            await ReadOneAsync(buffer);

            buffer.TryWrite(Event(4));

            Assert.True((await waiting).Accepted);
            Assert.Equal(3, await ReadOneAsync(buffer));
        }
    }

    [Fact]
    public async Task Complete_WhenOneReaderStopsAfterTheLastEvent_EndsTheOtherReaders()
    {
        using var buffer = SequencedBuffer(FeatureStreamBackpressureMode.Wait);
        Assert.True(buffer.TryWrite(Event(1)).Accepted);
        buffer.Complete();

        Assert.Equal(1, await ReadOneAsync(buffer));

        Assert.Equal(0, await buffer.ReadAllAsync(_failFast.Token).CountAsync());
    }

    [Fact]
    public async Task Dispose_WhileAReaderWaits_EndsTheReader()
    {
        var buffer = SequencedBuffer(FeatureStreamBackpressureMode.Wait);
        var reading = buffer.ReadAllAsync(_failFast.Token).CountAsync();

        buffer.Dispose();

        Assert.Equal(0, await reading);
    }

    [Fact]
    public async Task Dispose_WithEventsBuffered_DeliversThemAndThenEndsTheReader()
    {
        var buffer = new FeatureStreamEventBuffer(new FeatureStreamBackpressureOptions { Capacity = 3 });
        foreach (var sequence in Enumerable.Range(1, 3))
        {
            Assert.True(buffer.TryWrite(Event(sequence)).Accepted);
        }

        var received = new List<long>();
        await foreach (var featureEvent in buffer.ReadAllAsync(_failFast.Token))
        {
            buffer.Dispose();
            received.Add(featureEvent.SequenceNumber!.Value);
        }

        Assert.Equal([1, 2, 3], received);
    }

    private static FeatureStreamEventBuffer SequencedBuffer(FeatureStreamBackpressureMode mode)
        => new(new FeatureStreamBackpressureOptions { Capacity = 1, Mode = mode }, new FeatureStreamEventProcessor());

    private async Task<long> ReadOneAsync(FeatureStreamEventBuffer buffer)
        => (await buffer.ReadAllAsync(_failFast.Token).FirstAsync()).SequenceNumber!.Value;

    private static FeatureStreamEvent Event(long sequence) => new()
    {
        SubscriptionId = "subscription",
        Kind = FeatureStreamEventKind.Insert,
        Source = new FeatureSource { ServiceId = "parks", LayerId = 0 },
        SequenceNumber = sequence,
        Timestamp = DateTimeOffset.UnixEpoch,
    };
}
