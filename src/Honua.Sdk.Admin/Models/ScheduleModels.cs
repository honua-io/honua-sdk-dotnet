// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Honua.Sdk.Abstractions.Serialization;

namespace Honua.Sdk.Admin.Models;

/// <summary>Publication target kind for a published workflow.</summary>
[JsonConverter(typeof(HonuaStringEnumConverter<WorkflowPublicationTarget>))]
public enum WorkflowPublicationTarget
{
    /// <summary>A value this SDK version does not know, or no value.</summary>
    Unknown,

    /// <summary>On-demand asynchronous job publication.</summary>
    Job,

    /// <summary>Cron-scheduled recurring publication.</summary>
    Schedule,

    /// <summary>OGC API Processes endpoint publication.</summary>
    ProcessEndpoint,
}

/// <summary>Activation state of a workflow publication.</summary>
[JsonConverter(typeof(HonuaStringEnumConverter<WorkflowPublicationStatus>))]
public enum WorkflowPublicationStatus
{
    /// <summary>A value this SDK version does not know, or no value.</summary>
    Unknown,

    /// <summary>Publication is active and armed for execution.</summary>
    Active,

    /// <summary>Publication is paused and will not trigger automatically.</summary>
    Disabled,
}

/// <summary>Cron schedule specification for a scheduled workflow publication.</summary>
public sealed record WorkflowSchedule
{
    /// <summary>Cron expression controlling trigger cadence.</summary>
    [JsonPropertyName("cronExpression")]
    public required string CronExpression { get; init; }

    /// <summary>Optional IANA time zone identifier for evaluating the cron expression.</summary>
    [JsonPropertyName("timeZone")]
    public string? TimeZone { get; init; }

    /// <summary>Whether the schedule is enabled upon publication.</summary>
    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; } = true;
}

/// <summary>Single validation failure entry reported during workflow publication validation.</summary>
public sealed class WorkflowValidationFailure
{
    /// <summary>Machine-readable validation failure code.</summary>
    [JsonPropertyName("code")]
    public string Code { get; init; } = string.Empty;

    /// <summary>Human-readable validation failure description.</summary>
    [JsonPropertyName("message")]
    public string Message { get; init; } = string.Empty;

    /// <summary>Optional field path pointing to the invalid setting.</summary>
    [JsonPropertyName("fieldPath")]
    public string? FieldPath { get; init; }
}

/// <summary>Eligibility and validation summary attached to a workflow publication.</summary>
public sealed class WorkflowValidationResult
{
    /// <summary>Whether the published workflow passed validation.</summary>
    [JsonPropertyName("isValid")]
    public bool IsValid { get; init; }

    /// <summary>Validation failures, if any.</summary>
    [JsonPropertyName("failures")]
    public IReadOnlyList<WorkflowValidationFailure> Failures { get; init; } = [];

    /// <summary>Non-blocking validation warnings, if any.</summary>
    [JsonPropertyName("warnings")]
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Deterministic hash of the validated workflow definition.</summary>
    [JsonPropertyName("packageHash")]
    public string? PackageHash { get; init; }
}

/// <summary>Workflow publication record returned by <c>/api/v1/console/workflow-publications</c>.</summary>
public sealed class WorkflowPublicationResponse
{
    /// <summary>Unique publication identifier.</summary>
    [JsonPropertyName("publicationId")]
    public string PublicationId { get; init; } = string.Empty;

    /// <summary>Source workflow package identifier.</summary>
    [JsonPropertyName("packageId")]
    public string PackageId { get; init; } = string.Empty;

    /// <summary>Published workflow version number.</summary>
    [JsonPropertyName("packageVersion")]
    public int PackageVersion { get; init; }

    /// <summary>Content hash of the published workflow version.</summary>
    [JsonPropertyName("packageHash")]
    public string PackageHash { get; init; } = string.Empty;

    /// <summary>Target mode (<see cref="WorkflowPublicationTarget.Schedule"/>, <see cref="WorkflowPublicationTarget.Job"/>, or <see cref="WorkflowPublicationTarget.ProcessEndpoint"/>).</summary>
    [JsonPropertyName("target")]
    public WorkflowPublicationTarget Target { get; init; }

    /// <summary>Current activation state of the publication.</summary>
    [JsonPropertyName("status")]
    public WorkflowPublicationStatus Status { get; init; }

    /// <summary>Optional OGC process identifier for endpoint publications.</summary>
    [JsonPropertyName("processId")]
    public string? ProcessId { get; init; }

    /// <summary>Cron schedule attached to this publication, if scheduled.</summary>
    [JsonPropertyName("schedule")]
    public WorkflowSchedule? Schedule { get; init; }

    /// <summary>Underlying durable workflow definition identifier, if armed.</summary>
    [JsonPropertyName("workflowDefinitionId")]
    public string? WorkflowDefinitionId { get; init; }

    /// <summary>Published endpoint path, if exposed as a process endpoint.</summary>
    [JsonPropertyName("endpointPath")]
    public string? EndpointPath { get; init; }

    /// <summary>Validation eligibility snapshot for the publication.</summary>
    [JsonPropertyName("eligibility")]
    public WorkflowValidationResult Eligibility { get; init; } = new();

    /// <summary>UTC timestamp when the publication was created.</summary>
    [JsonPropertyName("createdAt")]
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>Optional actor who created the publication.</summary>
    [JsonPropertyName("createdBy")]
    public string? CreatedBy { get; init; }

    /// <summary>Provenance metadata captured at publication time.</summary>
    [JsonPropertyName("provenance")]
    public IReadOnlyDictionary<string, string> Provenance { get; init; } = new Dictionary<string, string>();
}

/// <summary>Envelope payload listing workflow publications.</summary>
public sealed class WorkflowPublicationListResponse
{
    /// <summary>Workflow publication items returned by the server.</summary>
    [JsonPropertyName("items")]
    public IReadOnlyList<WorkflowPublicationResponse> Items { get; init; } = [];
}

/// <summary>Request payload for publishing a workflow version on a recurring schedule.</summary>
public sealed record PublishWorkflowScheduleRequest
{
    /// <summary>Workflow package identifier to publish.</summary>
    public required string PackageId { get; init; }

    /// <summary>Version number of the workflow to publish.</summary>
    public required int PackageVersion { get; init; }

    /// <summary>Cron schedule configuration.</summary>
    public required WorkflowSchedule Schedule { get; init; }

    /// <summary>Optional explicit publication identifier.</summary>
    public string? PublicationId { get; init; }

    /// <summary>Whether the published schedule starts enabled.</summary>
    public bool Enabled { get; init; } = true;
}

/// <summary>Request payload for triggering an immediate run of a published workflow.</summary>
public sealed record RunWorkflowPublicationRequest
{
    /// <summary>Optional idempotency key to deduplicate retried triggers.</summary>
    [JsonPropertyName("idempotencyKey")]
    public string? IdempotencyKey { get; init; }

    /// <summary>Optional key/value parameter overrides for the triggered run.</summary>
    [JsonPropertyName("parameters")]
    public IReadOnlyDictionary<string, string> Parameters { get; init; } = new Dictionary<string, string>();
}

/// <summary>Result returned when triggering a run for a workflow publication.</summary>
public sealed class WorkflowPublicationRunResult
{
    /// <summary>Publication identifier that was executed.</summary>
    [JsonPropertyName("publicationId")]
    public string PublicationId { get; init; } = string.Empty;

    /// <summary>Source workflow package identifier.</summary>
    [JsonPropertyName("packageId")]
    public string PackageId { get; init; } = string.Empty;

    /// <summary>Executed workflow version number.</summary>
    [JsonPropertyName("packageVersion")]
    public int PackageVersion { get; init; }

    /// <summary>Target mode of the executed publication.</summary>
    [JsonPropertyName("target")]
    public WorkflowPublicationTarget Target { get; init; }

    /// <summary>Optional job identifier created for the run.</summary>
    [JsonPropertyName("jobId")]
    public string? JobId { get; init; }

    /// <summary>Optional durable workflow run identifier.</summary>
    [JsonPropertyName("workflowRunId")]
    public string? WorkflowRunId { get; init; }

    /// <summary>Provenance metadata recorded for the run.</summary>
    [JsonPropertyName("provenance")]
    public IReadOnlyDictionary<string, string> Provenance { get; init; } = new Dictionary<string, string>();
}

internal sealed record PublishWorkflowPackageWireRequest
{
    [JsonPropertyName("publicationId")]
    public string? PublicationId { get; init; }

    [JsonPropertyName("target")]
    public required WorkflowPublicationTarget Target { get; init; }

    [JsonPropertyName("schedule")]
    public WorkflowSchedule? Schedule { get; init; }

    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; } = true;
}

internal sealed record SetWorkflowPublicationStatusWireRequest
{
    [JsonPropertyName("status")]
    public required WorkflowPublicationStatus Status { get; init; }
}
