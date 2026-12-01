// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.OgcFeatures.Temporal.Models;

/// <summary>Request to plan a governed temporal rollback to a target checkpoint.</summary>
public sealed record TemporalRollbackPlanRequest
{
    /// <summary>Target checkpoint to evaluate for rollback.</summary>
    public required TemporalCheckpoint Checkpoint { get; init; }
}

/// <summary>Request to execute an approved temporal rollback as a forward corrective job.</summary>
public sealed record TemporalRollbackExecuteRequest
{
    /// <summary>Target checkpoint to roll back to.</summary>
    public required TemporalCheckpoint Checkpoint { get; init; }

    /// <summary>Explicit operator approval flag required when the rollback plan demands approval.</summary>
    public bool Approved { get; init; }

    /// <summary>Optional operator reason recorded in the rollback audit trail.</summary>
    public string? Reason { get; init; }
}

/// <summary>Validation or compatibility finding produced when planning a temporal rollback.</summary>
public sealed record TemporalRollbackFinding
{
    /// <summary>Stable machine code identifying the finding.</summary>
    [JsonPropertyName("code")]
    public string Code { get; init; } = string.Empty;

    /// <summary>Severity level (Info, Warning, or Error).</summary>
    [JsonPropertyName("severity")]
    public string Severity { get; init; } = string.Empty;

    /// <summary>Human-readable finding description.</summary>
    [JsonPropertyName("message")]
    public string Message { get; init; } = string.Empty;
}

/// <summary>Governed rollback plan describing impact, findings, and approval requirements.</summary>
public sealed record TemporalRollbackPlan
{
    /// <summary>Service identifier.</summary>
    [JsonPropertyName("serviceId")]
    public string ServiceId { get; init; } = string.Empty;

    /// <summary>Layer identifier.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Resolved target checkpoint for the rollback.</summary>
    [JsonPropertyName("targetCheckpoint")]
    public TemporalResolvedCheckpoint TargetCheckpoint { get; init; } = new();

    /// <summary>Current head generation of the layer when planned.</summary>
    [JsonPropertyName("currentGeneration")]
    public long CurrentGeneration { get; init; }

    /// <summary>Plan executability state (Supported, Blocked, ScriptRequired, JobRequired, or Manual).</summary>
    [JsonPropertyName("state")]
    public string State { get; init; } = string.Empty;

    /// <summary>Estimated number of features affected by the rollback.</summary>
    [JsonPropertyName("affectedFeatureCount")]
    public int AffectedFeatureCount { get; init; }

    /// <summary>Validation findings detected during rollback planning.</summary>
    [JsonPropertyName("validationFindings")]
    public IReadOnlyList<TemporalRollbackFinding> ValidationFindings { get; init; } = [];

    /// <summary>Schema or compatibility findings detected during rollback planning.</summary>
    [JsonPropertyName("compatibilityFindings")]
    public IReadOnlyList<TemporalRollbackFinding> CompatibilityFindings { get; init; } = [];

    /// <summary>Whether executing this rollback requires explicit approval.</summary>
    [JsonPropertyName("requiresApproval")]
    public bool RequiresApproval { get; init; }
}

/// <summary>Accepted corrective job handle returned when executing a temporal rollback.</summary>
public sealed record TemporalRollbackJob
{
    /// <summary>Identifier of the corrective job created to execute the rollback.</summary>
    [JsonPropertyName("jobId")]
    public string JobId { get; init; } = string.Empty;

    /// <summary>Service identifier.</summary>
    [JsonPropertyName("serviceId")]
    public string ServiceId { get; init; } = string.Empty;

    /// <summary>Layer identifier.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Resolved target checkpoint for the rollback.</summary>
    [JsonPropertyName("targetCheckpoint")]
    public TemporalResolvedCheckpoint TargetCheckpoint { get; init; } = new();

    /// <summary>Current status of the corrective rollback job.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;
}

internal sealed class TemporalRollbackPlanRequestBody
{
    public required TemporalCheckpointRequestBody Checkpoint { get; init; }
}

internal sealed class TemporalRollbackExecuteRequestBody
{
    public required TemporalCheckpointRequestBody Checkpoint { get; init; }

    public bool Approved { get; init; }

    public string? Reason { get; init; }
}
