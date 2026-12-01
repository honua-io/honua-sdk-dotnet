// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.OgcFeatures.Temporal.Models;

/// <summary>Request parameters for computing a classified diff between two temporal checkpoints.</summary>
public sealed record TemporalDiffRequest
{
    /// <summary>Starting checkpoint for the diff comparison.</summary>
    public required TemporalCheckpoint From { get; init; }

    /// <summary>Optional ending checkpoint; defaults to the layer's current generation when omitted.</summary>
    public TemporalCheckpoint? To { get; init; }

    /// <summary>Maximum number of feature diffs to return in this page.</summary>
    public int? Limit { get; init; }

    /// <summary>Opaque pagination cursor returned by a previous diff response.</summary>
    public string? Cursor { get; init; }
}

/// <summary>Summary counts of classified changes in a temporal diff.</summary>
public sealed record TemporalDiffSummary
{
    /// <summary>Number of features added between checkpoints.</summary>
    [JsonPropertyName("added")]
    public int Added { get; init; }

    /// <summary>Number of features removed between checkpoints.</summary>
    [JsonPropertyName("removed")]
    public int Removed { get; init; }

    /// <summary>Number of features with attribute changes.</summary>
    [JsonPropertyName("attributeChanged")]
    public int AttributeChanged { get; init; }

    /// <summary>Number of features with geometry changes.</summary>
    [JsonPropertyName("geometryChanged")]
    public int GeometryChanged { get; init; }

    /// <summary>Total number of changed features in the diff.</summary>
    [JsonPropertyName("total")]
    public int Total { get; init; }
}

/// <summary>Single attribute change recorded inside a feature diff.</summary>
public sealed record TemporalFieldChange
{
    /// <summary>Attribute field name.</summary>
    [JsonPropertyName("field")]
    public string Field { get; init; } = string.Empty;

    /// <summary>Previous attribute value as JSON, when present and unmasked.</summary>
    [JsonPropertyName("oldValue")]
    public JsonElement? OldValue { get; init; }

    /// <summary>New attribute value as JSON, when present and unmasked.</summary>
    [JsonPropertyName("newValue")]
    public JsonElement? NewValue { get; init; }

    /// <summary>Whether the field values were redacted by a masking policy.</summary>
    [JsonPropertyName("masked")]
    public bool Masked { get; init; }
}

/// <summary>Classified change entry for a single feature in a temporal diff.</summary>
public sealed record TemporalFeatureDiff
{
    /// <summary>Feature object identifier.</summary>
    [JsonPropertyName("objectId")]
    public long ObjectId { get; init; }

    /// <summary>Primary change classification (Added, Removed, AttributeChanged, or GeometryChanged).</summary>
    [JsonPropertyName("primaryClass")]
    public string PrimaryClass { get; init; } = string.Empty;

    /// <summary>All applicable change classifications for this feature.</summary>
    [JsonPropertyName("classes")]
    public IReadOnlyList<string> Classes { get; init; } = [];

    /// <summary>Whether the feature geometry changed between checkpoints.</summary>
    [JsonPropertyName("geometryChanged")]
    public bool GeometryChanged { get; init; }

    /// <summary>Attribute-level changes for this feature.</summary>
    [JsonPropertyName("fieldChanges")]
    public IReadOnlyList<TemporalFieldChange> FieldChanges { get; init; } = [];

    /// <summary>Attribution details for the change, when available and permitted.</summary>
    [JsonPropertyName("attribution")]
    public TemporalAttribution? Attribution { get; init; }
}

/// <summary>Paged result from a temporal diff query between two checkpoints.</summary>
public sealed record TemporalDiffResult
{
    /// <summary>Service identifier.</summary>
    [JsonPropertyName("serviceId")]
    public string ServiceId { get; init; } = string.Empty;

    /// <summary>Layer identifier.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Resolved starting checkpoint.</summary>
    [JsonPropertyName("from")]
    public TemporalResolvedCheckpoint From { get; init; } = new();

    /// <summary>Resolved ending checkpoint.</summary>
    [JsonPropertyName("to")]
    public TemporalResolvedCheckpoint To { get; init; } = new();

    /// <summary>Aggregate counts of changed features.</summary>
    [JsonPropertyName("summary")]
    public TemporalDiffSummary Summary { get; init; } = new();

    /// <summary>Feature-level diffs in this page.</summary>
    [JsonPropertyName("changes")]
    public IReadOnlyList<TemporalFeatureDiff> Changes { get; init; } = [];

    /// <summary>Opaque pagination cursor for the next page of changes, or null when complete.</summary>
    [JsonPropertyName("nextCursor")]
    public string? NextCursor { get; init; }
}
