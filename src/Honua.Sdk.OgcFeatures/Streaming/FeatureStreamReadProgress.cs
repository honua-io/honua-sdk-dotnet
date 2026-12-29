// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.OgcFeatures.Streaming;

internal readonly record struct FeatureStreamPosition(string? ResumeToken, long? SequenceNumber)
{
    public static FeatureStreamPosition Of(FeatureStreamEvent item)
        => new(string.IsNullOrWhiteSpace(item.ResumeToken) ? null : item.ResumeToken, item.SequenceNumber);

    public bool IsKnown => ResumeToken is not null || SequenceNumber is not null;

    public FeatureStreamPosition After(FeatureStreamPosition earlier)
        => new(ResumeToken ?? earlier.ResumeToken, SequenceNumber ?? earlier.SequenceNumber);
}

// Resuming skips every event up to the position, so the position stays before each event that no reader has taken.
// The server replays the subscriptions one after another, so a later event can have a lower sequence number.
internal sealed class FeatureStreamReadProgress(FeatureStreamPosition start)
{
    private readonly Lock _gate = new();
    private readonly LinkedList<Step> _steps = new();
    private readonly Dictionary<FeatureStreamEvent, LinkedListNode<Step>> _unread = new(ReferenceEqualityComparer.Instance);
    private readonly FeatureStreamPosition _start = start;
    private FeatureStreamPosition _reached = start;
    private FeatureStreamPosition _beforeReached = start;

    public FeatureStreamPosition Reached
    {
        get
        {
            lock (_gate)
            {
                // No cursor brings back a snapshot row, only a new snapshot does.
                if (_unread.Values.Any(node => !node.Value.Position.IsKnown))
                {
                    return default;
                }

                var behind = _unread.Values.Select(node => node.Value)
                    .Where(step => step.Position.SequenceNumber <= _reached.SequenceNumber)
                    .MinBy(step => step.Position.SequenceNumber);
                return behind is null ? _reached : PositionBefore(behind);
            }
        }
    }

    public int UnreadCount
    {
        get
        {
            lock (_gate)
            {
                return _unread.Count;
            }
        }
    }

    public void Receive(FeatureStreamEvent item, FeatureStreamSubscriptionBuffer? reader)
    {
        var position = FeatureStreamPosition.Of(item);
        if (!position.IsKnown && item.Kind != FeatureStreamEventKind.Insert)
        {
            return;
        }

        lock (_gate)
        {
            var step = _steps.AddLast(new Step(position, reader) { Before = LastPositionBefore(position.SequenceNumber) });
            if (reader is { IsReleased: false })
            {
                _unread.Add(item, step);
            }
            else
            {
                Pass(step);
            }
        }
    }

    public void Take(FeatureStreamEvent item)
    {
        lock (_gate)
        {
            if (_unread.Remove(item, out var step))
            {
                var reader = step.Value.Reader!;
                reader.Position = step.Value.Position.After(reader.Position);
                Pass(step);
            }
        }
    }

    // The caller ended the subscription or starts it again elsewhere, so its earlier events hold nothing back any more.
    public void Release(string subscriptionId, FeatureStreamSubscriptionBuffer? reader)
    {
        lock (_gate)
        {
            reader?.IsReleased = true;
            foreach (var (item, step) in _unread.Where(entry => entry.Value.Value.Reader?.SubscriptionId == subscriptionId).ToArray())
            {
                _unread.Remove(item);
                Pass(step);
            }
        }
    }

    private FeatureStreamPosition LastPositionBefore(long? sequence)
        => _reached.SequenceNumber < sequence ? _reached
            : _beforeReached.SequenceNumber < sequence ? _beforeReached
            : default;

    private FeatureStreamPosition PositionBefore(Step step)
    {
        var taken = step.Reader!.Position;
        if (taken.IsKnown && !(taken.SequenceNumber >= step.Position.SequenceNumber)
            && (!step.Before.IsKnown || taken.SequenceNumber > step.Before.SequenceNumber))
        {
            return taken;
        }

        return step.Before.IsKnown ? step.Before : _start;
    }

    // Two passed neighbours become one step, so only events that nobody has read take up memory.
    private void Pass(LinkedListNode<Step> step)
    {
        step.Value.IsPassed = true;
        if (step.Next is { Value.IsPassed: true } next)
        {
            next.Value.Position = next.Value.Position.After(step.Value.Position);
            _steps.Remove(step);
            step = next;
        }

        if (step.Previous is { Value.IsPassed: true } previous)
        {
            step.Value.Position = step.Value.Position.After(previous.Value.Position);
            _steps.Remove(previous);
        }

        if (_steps.First is { Value.IsPassed: true } first)
        {
            var reached = first.Value.Position.After(_reached);
            _beforeReached = reached.SequenceNumber > _reached.SequenceNumber ? _reached : _beforeReached;
            _reached = reached;
            _steps.RemoveFirst();
        }
    }

    private sealed class Step(FeatureStreamPosition position, FeatureStreamSubscriptionBuffer? reader)
    {
        public FeatureStreamPosition Position { get; set; } = position;

        public FeatureStreamSubscriptionBuffer? Reader { get; } = reader;

        public FeatureStreamPosition Before { get; init; }

        public bool IsPassed { get; set; }
    }
}
