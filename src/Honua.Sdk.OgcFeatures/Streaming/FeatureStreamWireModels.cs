// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.OgcFeatures.Streaming;

internal sealed record FeatureStreamControlFrame
{
    public required string Type { get; init; }

    public string? SubscriptionId { get; init; }

    public string? ClientLabel { get; init; }

    public string? ServiceId { get; init; }

    public int? LayerId { get; init; }

    public double[]? Bbox { get; init; }

    public string? BboxCrs { get; init; }

    public string? Filter { get; init; }

    public string? FilterLang { get; init; }

    public string? Datetime { get; init; }

    public string? Cursor { get; init; }

    public string? Mode { get; init; }
}

internal sealed record WireFeatureChangeFrame
{
    public string? Type { get; init; }

    public string? EventId { get; init; }

    public long Cursor { get; init; }

    public string? ResumeCursor { get; init; }

    public long? Sequence { get; init; }

    public DateTimeOffset Timestamp { get; init; }

    public string? SourceId { get; init; }

    public string? ServiceId { get; init; }

    public int LayerId { get; init; }

    public string? FeatureId { get; init; }

    public long? ObjectId { get; init; }

    public string? Operation { get; init; }

    public string? SubscriptionId { get; init; }

    public JsonElement? Geometry { get; init; }

    public Dictionary<string, JsonElement>? Attributes { get; init; }
}

internal sealed record WireStatusFrame
{
    public string? Type { get; init; }

    public string? Status { get; init; }

    public string? Message { get; init; }

    public DateTimeOffset Timestamp { get; init; }

    public Guid? SessionId { get; init; }

    public string? SubscriptionId { get; init; }

    public long? Cursor { get; init; }
}

internal sealed record WireErrorFrame
{
    public string? Type { get; init; }

    public string? Code { get; init; }

    public string? Message { get; init; }

    public string? SubscriptionId { get; init; }
}

internal sealed record WireHeartbeatFrame
{
    public string? Type { get; init; }

    public DateTimeOffset Timestamp { get; init; }
}

internal sealed record WireResetFrame
{
    public string? Type { get; init; }

    public string? Reason { get; init; }

    public string? Head { get; init; }
}

internal sealed record WireSnapshotFeatureFrame
{
    public string? SubscriptionId { get; init; }

    public long Sequence { get; init; }

    public long Cursor { get; init; }

    public string? ServiceId { get; init; }

    public int LayerId { get; init; }

    public string? FeatureId { get; init; }

    public long? ObjectId { get; init; }

    public JsonElement? Geometry { get; init; }

    public Dictionary<string, JsonElement>? Attributes { get; init; }
}

internal sealed record WireSnapshotEndFrame
{
    public string? SubscriptionId { get; init; }

    public long Sequence { get; init; }

    public long Cursor { get; init; }

    public string? ResumeCursor { get; init; }

    public long FeatureCount { get; init; }

    public bool Complete { get; init; }
}

internal sealed record WireSnapshotFrame
{
    public string? SnapshotId { get; init; }

    public string? SubscriptionId { get; init; }

    public long Sequence { get; init; }

    public long Cursor { get; init; }

    public string? ResumeCursor { get; init; }

    public string? ServiceId { get; init; }

    public bool Complete { get; init; }

    public DateTimeOffset Timestamp { get; init; }

    public WireSnapshotBatchFeature[]? Features { get; init; }
}

internal sealed record WireSnapshotBatchFeature
{
    public string? Id { get; init; }

    public string? SourceId { get; init; }

    public int LayerId { get; init; }

    public WireSnapshotGeoJsonFeature? Feature { get; init; }
}

internal sealed record WireSnapshotGeoJsonFeature
{
    public string? Id { get; init; }

    public JsonElement? Geometry { get; init; }

    public Dictionary<string, JsonElement>? Properties { get; init; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(FeatureStreamControlFrame))]
[JsonSerializable(typeof(WireFeatureChangeFrame))]
[JsonSerializable(typeof(WireStatusFrame))]
[JsonSerializable(typeof(WireErrorFrame))]
[JsonSerializable(typeof(WireHeartbeatFrame))]
[JsonSerializable(typeof(WireResetFrame))]
[JsonSerializable(typeof(WireSnapshotFeatureFrame))]
[JsonSerializable(typeof(WireSnapshotEndFrame))]
[JsonSerializable(typeof(WireSnapshotFrame))]
[JsonSerializable(typeof(WireSnapshotBatchFeature))]
[JsonSerializable(typeof(WireSnapshotBatchFeature[]))]
[JsonSerializable(typeof(WireSnapshotGeoJsonFeature))]
[JsonSerializable(typeof(Dictionary<string, JsonElement>))]
internal sealed partial class FeatureStreamJsonContext : JsonSerializerContext
{
}
