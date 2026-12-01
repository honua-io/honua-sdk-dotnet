// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json.Serialization;

namespace Honua.Sdk.OgcFeatures.Temporal.Models;

/// <summary>Supported temporal checkpoint selector kinds matching the Honua temporal history API.</summary>
public enum TemporalCheckpointKind
{
    /// <summary>Monotonic change-log generation number.</summary>
    Generation = 0,

    /// <summary>ISO-8601 UTC timestamp.</summary>
    Timestamp = 1,

    /// <summary>Database or service transaction identifier.</summary>
    Transaction = 2,

    /// <summary>Published release identifier.</summary>
    Release = 3,

    /// <summary>Job identifier that produced a change set.</summary>
    Job = 4,

    /// <summary>Edit session identifier.</summary>
    EditSession = 5,

    /// <summary>Operator-assigned named checkpoint.</summary>
    Named = 6,
}

/// <summary>Target checkpoint selector for temporal diff and rollback operations.</summary>
public sealed record TemporalCheckpoint
{
    /// <summary>Kind of checkpoint identifier supplied.</summary>
    public required TemporalCheckpointKind Kind { get; init; }

    /// <summary>String value for non-generation checkpoints (for example ISO-8601 timestamp or named tag).</summary>
    public string? Value { get; init; }

    /// <summary>Numeric generation when <see cref="Kind"/> is <see cref="TemporalCheckpointKind.Generation"/>.</summary>
    public long? Generation { get; init; }

    /// <summary>Creates a generation checkpoint.</summary>
    public static TemporalCheckpoint ForGeneration(long generation)
        => new() { Kind = TemporalCheckpointKind.Generation, Generation = generation };

    /// <summary>Creates a timestamp checkpoint formatted as UTC ISO-8601.</summary>
    public static TemporalCheckpoint ForTimestamp(DateTimeOffset timestamp)
        => new()
        {
            Kind = TemporalCheckpointKind.Timestamp,
            Value = timestamp.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
        };

    /// <summary>Creates a named checkpoint.</summary>
    public static TemporalCheckpoint ForNamed(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new() { Kind = TemporalCheckpointKind.Named, Value = name.Trim() };
    }

    /// <summary>Creates a job checkpoint.</summary>
    public static TemporalCheckpoint ForJob(string jobId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);
        return new() { Kind = TemporalCheckpointKind.Job, Value = jobId.Trim() };
    }

    internal string ToQueryParameter()
    {
        if (Kind == TemporalCheckpointKind.Generation)
        {
            if (Generation.HasValue)
            {
                return Generation.Value.ToString(CultureInfo.InvariantCulture);
            }

            if (!string.IsNullOrWhiteSpace(Value))
            {
                return string.Concat("generation:", Value.Trim());
            }

            throw new ArgumentException("A generation checkpoint requires a Generation or Value.", nameof(Generation));
        }

        if (string.IsNullOrWhiteSpace(Value))
        {
            throw new ArgumentException($"A {Kind} checkpoint requires a non-empty Value.", nameof(Value));
        }

        var kindPrefix = Kind switch
        {
            TemporalCheckpointKind.Timestamp => "timestamp",
            TemporalCheckpointKind.Transaction => "transaction",
            TemporalCheckpointKind.Release => "release",
            TemporalCheckpointKind.Job => "job",
            TemporalCheckpointKind.EditSession => "editsession",
            TemporalCheckpointKind.Named => "named",
            _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, "Unsupported temporal checkpoint kind."),
        };

        return string.Concat(kindPrefix, ":", Value.Trim());
    }

    internal TemporalCheckpointRequestBody ToRequestBody()
        => new()
        {
            Kind = Kind.ToString(),
            Value = string.IsNullOrWhiteSpace(Value) ? null : Value.Trim(),
            Generation = Generation,
        };
}

/// <summary>Resolved temporal checkpoint returned by diff, rollback plan, and rollback execution responses.</summary>
public sealed record TemporalResolvedCheckpoint
{
    /// <summary>Requested checkpoint kind name.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = string.Empty;

    /// <summary>Requested checkpoint value, when applicable.</summary>
    [JsonPropertyName("value")]
    public string? Value { get; init; }

    /// <summary>Resolved monotonic generation number.</summary>
    [JsonPropertyName("generation")]
    public long Generation { get; init; }
}

/// <summary>Attribution metadata identifying the actor and source behind a temporal change.</summary>
public sealed record TemporalAttribution
{
    /// <summary>Actor identifier responsible for the change, subject to masking.</summary>
    [JsonPropertyName("actor")]
    public string? Actor { get; init; }

    /// <summary>Source category that produced the change (for example EditSession, Import, Job, Rollback).</summary>
    [JsonPropertyName("source")]
    public string Source { get; init; } = string.Empty;

    /// <summary>Operation label recorded for the change, when available.</summary>
    [JsonPropertyName("operation")]
    public string? Operation { get; init; }

    /// <summary>Source-specific correlation or job identifier, when available.</summary>
    [JsonPropertyName("sourceId")]
    public string? SourceId { get; init; }
}

internal sealed class TemporalCheckpointRequestBody
{
    public required string Kind { get; init; }

    public string? Value { get; init; }

    public long? Generation { get; init; }
}
