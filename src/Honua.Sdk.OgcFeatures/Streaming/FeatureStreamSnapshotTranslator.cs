// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;

namespace Honua.Sdk.OgcFeatures.Streaming;

internal static class FeatureStreamSnapshotTranslator
{
    public static IReadOnlyList<FeatureStreamEvent> TranslateSnapshotFeature(string json, string? connectionId)
    {
        var frame = JsonSerializer.Deserialize(json, FeatureStreamJsonContext.Default.WireSnapshotFeatureFrame);
        if (frame is null)
        {
            return [];
        }

        return
        [
            new FeatureStreamEvent
            {
                ProviderName = FeatureStreamWireTranslator.ProviderName,
                ConnectionId = connectionId,
                SubscriptionId = frame.SubscriptionId ?? FeatureStreamWireTranslator.DefaultSubscriptionId,
                Source = new FeatureSource { ServiceId = frame.ServiceId, LayerId = frame.LayerId },
                Kind = FeatureStreamEventKind.Insert,
                FeatureId = frame.FeatureId,
                ObjectId = frame.ObjectId,
                Timestamp = DateTimeOffset.UtcNow,
                SequenceNumber = frame.Sequence,
                ResumeToken = FeatureStreamWireTranslator.FormatCursor(frame.Cursor),
                Attributes = FeatureStreamWireTranslator.CloneAttributes(frame.Attributes),
                Geometry = frame.Geometry.HasValue ? frame.Geometry.Value.Clone() : null,
            },
        ];
    }

    public static IReadOnlyList<FeatureStreamEvent> TranslateSnapshotEnd(string json, string? connectionId)
    {
        var frame = JsonSerializer.Deserialize(json, FeatureStreamJsonContext.Default.WireSnapshotEndFrame);
        if (frame is null || frame.Complete)
        {
            return [];
        }

        return
        [
            CreateIncompleteSnapshotError(
                frame.SubscriptionId ?? FeatureStreamWireTranslator.DefaultSubscriptionId,
                connectionId,
                frame.Sequence),
        ];
    }

    public static IReadOnlyList<FeatureStreamEvent> TranslateSnapshotBatch(string json, string? connectionId)
    {
        var frame = JsonSerializer.Deserialize(json, FeatureStreamJsonContext.Default.WireSnapshotFrame);
        if (frame is null)
        {
            return [];
        }

        var events = new List<FeatureStreamEvent>();
        if (frame.Features is { Length: > 0 } features)
        {
            for (var index = 0; index < features.Length; index++)
            {
                events.Add(ToSnapshotBatchEvent(frame, index, connectionId));
            }
        }

        if (!frame.Complete)
        {
            var error = CreateIncompleteSnapshotError(
                frame.SubscriptionId ?? FeatureStreamWireTranslator.DefaultSubscriptionId,
                connectionId,
                sequence: null);
            events.Add(frame.Timestamp == default ? error : error with { Timestamp = frame.Timestamp });
        }

        return events;
    }

    private static FeatureStreamEvent ToSnapshotBatchEvent(
        WireSnapshotFrame frame,
        int index,
        string? connectionId)
    {
        var item = frame.Features![index];
        var isSingleFeature = frame.Features.Length == 1;
        var snapshotId = string.IsNullOrWhiteSpace(frame.SnapshotId) ? "snapshot" : frame.SnapshotId;
        var sequenceToken = string.Concat(
            snapshotId,
            ":",
            frame.Sequence.ToString(CultureInfo.InvariantCulture),
            ":",
            index.ToString(CultureInfo.InvariantCulture));

        return new FeatureStreamEvent
        {
            ProviderName = FeatureStreamWireTranslator.ProviderName,
            ConnectionId = connectionId,
            SubscriptionId = frame.SubscriptionId ?? FeatureStreamWireTranslator.DefaultSubscriptionId,
            Source = new FeatureSource { ServiceId = frame.ServiceId, LayerId = item.LayerId },
            Kind = FeatureStreamEventKind.Insert,
            FeatureId = item.Feature?.Id ?? item.Id,
            ObjectId = long.TryParse(item.Feature?.Id ?? item.Id, NumberStyles.Integer, CultureInfo.InvariantCulture, out var oid)
                ? oid
                : null,
            Timestamp = frame.Timestamp == default ? DateTimeOffset.UtcNow : frame.Timestamp,
            SequenceNumber = isSingleFeature ? frame.Sequence : null,
            SequenceToken = sequenceToken,
            ResumeToken = frame.ResumeCursor ?? (frame.Complete ? FeatureStreamWireTranslator.FormatCursor(frame.Cursor) : null),
            Attributes = FeatureStreamWireTranslator.CloneAttributes(item.Feature?.Properties),
            Geometry = item.Feature?.Geometry is { } geom && geom.ValueKind != JsonValueKind.Null
                ? geom.Clone()
                : null,
        };
    }

    private static FeatureStreamEvent CreateIncompleteSnapshotError(
        string subscriptionId,
        string? connectionId,
        long? sequence)
        => new()
        {
            ProviderName = FeatureStreamWireTranslator.ProviderName,
            ConnectionId = connectionId,
            SubscriptionId = subscriptionId,
            Kind = FeatureStreamEventKind.Error,
            Timestamp = DateTimeOffset.UtcNow,
            SequenceNumber = sequence,
            Error = new FeatureEditError
            {
                Message = "Baseline snapshot was truncated before completion.",
                Details = "snapshot-incomplete",
            },
        };
}
