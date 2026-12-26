// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Features;

/// <summary>
/// Outcome returned when a feature stream event is accepted or rejected by sequence tracking.
/// </summary>
public enum FeatureStreamEventDecision
{
    /// <summary>The event was accepted.</summary>
    Accepted = 0,

    /// <summary>The event repeats the last accepted sequence number or sequence token.</summary>
    DuplicateSequence = 1,

    /// <summary>The event is older than the last accepted sequence number.</summary>
    StaleSequence = 2
}

/// <summary>
/// Result from applying sequence tracking to a feature stream event.
/// </summary>
public sealed record FeatureStreamEventProcessResult
{
    /// <summary>Sequence decision for the event.</summary>
    public required FeatureStreamEventDecision Decision { get; init; }

    /// <summary>Whether the event should be delivered to consumers.</summary>
    public bool Accepted => Decision == FeatureStreamEventDecision.Accepted;

    /// <summary>Last accepted monotonic sequence number for the event stream key.</summary>
    public long? LastSequenceNumber { get; init; }

    /// <summary>Last accepted sequence token for the event stream key.</summary>
    public string? LastSequenceToken { get; init; }
}

/// <summary>
/// Tracks feature stream sequence state and rejects duplicate or stale events.
/// </summary>
public sealed class FeatureStreamEventProcessor
{
    private readonly Dictionary<StreamKey, StreamCursor> _cursors = new();
    private readonly object _gate = new();

    /// <summary>
    /// Applies sequence tracking to a normalized feature stream event.
    /// </summary>
    public FeatureStreamEventProcessResult Process(FeatureStreamEvent featureEvent)
    {
        ArgumentNullException.ThrowIfNull(featureEvent);

        lock (_gate)
        {
            var key = GetCursorKey(featureEvent);
            var cursor = _cursors.GetValueOrDefault(key);
            var decision = Decide(featureEvent, cursor);
            if (decision is FeatureStreamEventDecision.Accepted)
            {
                cursor = new StreamCursor(
                    featureEvent.SequenceNumber ?? cursor.LastSequenceNumber,
                    featureEvent.SequenceToken ?? cursor.LastSequenceToken);
                _cursors[key] = cursor;
            }

            return ToResult(decision, cursor);
        }
    }

    internal FeatureStreamEventProcessResult Preview(FeatureStreamEvent featureEvent)
    {
        lock (_gate)
        {
            var cursor = _cursors.GetValueOrDefault(GetCursorKey(featureEvent));
            return ToResult(Decide(featureEvent, cursor), cursor);
        }
    }

    /// <summary>
    /// Clears all tracked stream cursors.
    /// </summary>
    public void Reset()
    {
        lock (_gate)
        {
            _cursors.Clear();
        }
    }

    private static FeatureStreamEventDecision Decide(FeatureStreamEvent featureEvent, StreamCursor cursor)
    {
        if (featureEvent.SequenceNumber is { } sequenceNumber)
        {
            return sequenceNumber == cursor.LastSequenceNumber ? FeatureStreamEventDecision.DuplicateSequence
                : sequenceNumber < cursor.LastSequenceNumber ? FeatureStreamEventDecision.StaleSequence
                : FeatureStreamEventDecision.Accepted;
        }

        return !string.IsNullOrWhiteSpace(featureEvent.SequenceToken) &&
            string.Equals(featureEvent.SequenceToken, cursor.LastSequenceToken, StringComparison.Ordinal)
            ? FeatureStreamEventDecision.DuplicateSequence
            : FeatureStreamEventDecision.Accepted;
    }

    private static FeatureStreamEventProcessResult ToResult(
        FeatureStreamEventDecision decision,
        StreamCursor cursor)
        => new()
        {
            Decision = decision,
            LastSequenceNumber = cursor.LastSequenceNumber,
            LastSequenceToken = cursor.LastSequenceToken
        };

    private static StreamKey GetCursorKey(FeatureStreamEvent featureEvent)
        => new(
            featureEvent.SubscriptionId,
            featureEvent.Source.ServiceId ?? string.Empty,
            featureEvent.Source.LayerId,
            featureEvent.Source.CollectionId ?? string.Empty,
            featureEvent.Source.TypeName ?? string.Empty);

    private readonly record struct StreamKey(
        string SubscriptionId,
        string ServiceId,
        int? LayerId,
        string CollectionId,
        string TypeName);

    private readonly record struct StreamCursor(long? LastSequenceNumber, string? LastSequenceToken);
}
