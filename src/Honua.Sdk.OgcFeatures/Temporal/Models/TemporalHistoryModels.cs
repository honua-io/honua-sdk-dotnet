// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.OgcFeatures.Temporal.Models;

/// <summary>Temporal history capabilities reported for a specific service layer.</summary>
public sealed record TemporalCapabilities
{
    /// <summary>Service identifier.</summary>
    [JsonPropertyName("serviceId")]
    public string ServiceId { get; init; } = string.Empty;

    /// <summary>Layer identifier within the service.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Human-readable layer name, when available.</summary>
    [JsonPropertyName("layerName")]
    public string? LayerName { get; init; }

    /// <summary>Whether the layer records temporal history.</summary>
    [JsonPropertyName("supportsHistory")]
    public bool SupportsHistory { get; init; }

    /// <summary>Whether the layer supports point-in-time as-of reads.</summary>
    [JsonPropertyName("supportsAsOf")]
    public bool SupportsAsOf { get; init; }

    /// <summary>Temporal column name configured on the layer, when present.</summary>
    [JsonPropertyName("temporalColumn")]
    public string? TemporalColumn { get; init; }

    /// <summary>Primary cursor kind supported by the layer (for example Generation or Timestamp).</summary>
    [JsonPropertyName("cursorKind")]
    public string CursorKind { get; init; } = string.Empty;

    /// <summary>Latest recorded change-log generation for the layer, when available.</summary>
    [JsonPropertyName("currentGeneration")]
    public long? CurrentGeneration { get; init; }

    /// <summary>Availability flags for extended temporal history operations.</summary>
    [JsonPropertyName("deferred")]
    public TemporalDeferredCapabilities Deferred { get; init; } = new();
}

/// <summary>Extended temporal history capability flags for diff, timeline, attribution, and rollback.</summary>
public sealed record TemporalDeferredCapabilities
{
    /// <summary>Whether checkpoint diffing is supported for the layer.</summary>
    [JsonPropertyName("supportsDiff")]
    public bool SupportsDiff { get; init; }

    /// <summary>Whether per-feature revision timelines are supported for the layer.</summary>
    [JsonPropertyName("supportsTimeline")]
    public bool SupportsTimeline { get; init; }

    /// <summary>Whether change attribution metadata is exposed for the layer.</summary>
    [JsonPropertyName("supportsAttribution")]
    public bool SupportsAttribution { get; init; }

    /// <summary>Whether governed rollback planning and execution are supported for the layer.</summary>
    [JsonPropertyName("supportsRollback")]
    public bool SupportsRollback { get; init; }
}

/// <summary>Query parameters for reading a layer's collapsed feature state as of a generation or timestamp.</summary>
public sealed record TemporalAsOfRequest
{
    /// <summary>Target change-log generation to query as of.</summary>
    public long? Generation { get; init; }

    /// <summary>Target UTC timestamp to query as of, when supported by the server.</summary>
    public DateTimeOffset? Timestamp { get; init; }

    internal const int DefaultLimit = 1000;
    internal const int MaxLimit = 10000;

    /// <summary>Maximum number of feature states to return: 1,000 when not set, and never more than 10,000.</summary>
    public int? Limit { get; init; }
}

/// <summary>Response from a temporal as-of read query.</summary>
public sealed record TemporalAsOfResult
{
    /// <summary>Service identifier.</summary>
    [JsonPropertyName("serviceId")]
    public string ServiceId { get; init; } = string.Empty;

    /// <summary>Layer identifier.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Cursor kind requested by the caller.</summary>
    [JsonPropertyName("requestedCursorKind")]
    public string RequestedCursorKind { get; init; } = string.Empty;

    /// <summary>Resolved generation at which feature state was reconstructed.</summary>
    [JsonPropertyName("resolvedGeneration")]
    public long ResolvedGeneration { get; init; }

    /// <summary>Current head generation of the layer at query time.</summary>
    [JsonPropertyName("currentGeneration")]
    public long CurrentGeneration { get; init; }

    /// <summary>Collapsed feature states at the resolved generation.</summary>
    [JsonPropertyName("features")]
    public IReadOnlyList<TemporalFeatureState> Features { get; init; } = [];

    /// <summary>Whether the result is as long as the limit allows, so the layer may have more feature states.</summary>
    [JsonIgnore]
    public bool MayBeIncomplete { get; init; }
}

/// <summary>Reconstructed state of one feature in a temporal as-of query.</summary>
public sealed record TemporalFeatureState
{
    /// <summary>Feature object identifier.</summary>
    [JsonPropertyName("objectId")]
    public long ObjectId { get; init; }

    /// <summary>Net operation at the resolved generation (Insert, Update, or Delete).</summary>
    [JsonPropertyName("operation")]
    public string Operation { get; init; } = string.Empty;

    /// <summary>ISO-8601 UTC timestamp of the change.</summary>
    [JsonPropertyName("changedAt")]
    public string ChangedAt { get; init; } = string.Empty;

    /// <summary>Feature attributes at the resolved generation as JSON elements.</summary>
    [JsonPropertyName("attributes")]
    public IReadOnlyDictionary<string, JsonElement>? Attributes { get; init; }
}

/// <summary>Request parameters for retrieving a feature's revision timeline.</summary>
public sealed record TemporalTimelineRequest
{
    /// <summary>Numeric feature object identifier whose revision history to retrieve.</summary>
    public required long FeatureId { get; init; }

    /// <summary>Maximum number of revisions to return in this page.</summary>
    public int? Limit { get; init; }

    /// <summary>Opaque pagination cursor returned by a previous timeline response.</summary>
    public string? Cursor { get; init; }
}

/// <summary>One recorded revision in a feature's temporal timeline.</summary>
public sealed record TemporalRevision
{
    /// <summary>Change-log generation of this revision.</summary>
    [JsonPropertyName("generation")]
    public long Generation { get; init; }

    /// <summary>Operation performed in this revision (Insert, Update, or Delete).</summary>
    [JsonPropertyName("operation")]
    public string Operation { get; init; } = string.Empty;

    /// <summary>ISO-8601 UTC timestamp when this revision occurred.</summary>
    [JsonPropertyName("changedAt")]
    public string ChangedAt { get; init; } = string.Empty;

    /// <summary>Attribution details for this revision, when permitted by masking policy.</summary>
    [JsonPropertyName("attribution")]
    public TemporalAttribution? Attribution { get; init; }
}

/// <summary>Paged revision timeline for a single feature.</summary>
public sealed record TemporalTimelineResult
{
    /// <summary>Service identifier.</summary>
    [JsonPropertyName("serviceId")]
    public string ServiceId { get; init; } = string.Empty;

    /// <summary>Layer identifier.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Feature object identifier.</summary>
    [JsonPropertyName("objectId")]
    public long ObjectId { get; init; }

    /// <summary>Current head generation of the layer.</summary>
    [JsonPropertyName("currentGeneration")]
    public long CurrentGeneration { get; init; }

    /// <summary>Ordered feature revisions in this page.</summary>
    [JsonPropertyName("revisions")]
    public IReadOnlyList<TemporalRevision> Revisions { get; init; } = [];

    /// <summary>Opaque cursor to retrieve the next page of revisions, or null when complete.</summary>
    [JsonPropertyName("nextCursor")]
    public string? NextCursor { get; init; }
}
