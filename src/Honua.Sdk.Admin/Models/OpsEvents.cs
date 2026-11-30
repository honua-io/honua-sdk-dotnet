// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace Honua.Sdk.Admin.Models;

/// <summary>Query filters for listing operational timeline events.</summary>
public sealed record OperateEventQuery
{
    /// <summary>Optional comma-separated event kind filter.</summary>
    public string? Kind { get; init; }

    /// <summary>Optional minimum event severity filter.</summary>
    public string? MinSeverity { get; init; }

    /// <summary>Optional request correlation identifier filter.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>Optional distributed trace identifier filter.</summary>
    public string? TraceId { get; init; }

    /// <summary>Optional HTTP request identifier filter.</summary>
    public string? RequestId { get; init; }

    /// <summary>Optional service identifier filter.</summary>
    public string? ServiceId { get; init; }

    /// <summary>Optional numeric layer identifier filter.</summary>
    public int? LayerId { get; init; }

    /// <summary>Optional resource reference filter.</summary>
    public string? ResourceRef { get; init; }

    /// <summary>Optional actor identifier filter.</summary>
    public string? Actor { get; init; }

    /// <summary>Optional operation identifier filter.</summary>
    public string? OperationId { get; init; }

    /// <summary>Optional release identifier filter.</summary>
    public string? ReleaseId { get; init; }

    /// <summary>Optional change-set identifier filter.</summary>
    public string? ChangeSetId { get; init; }

    /// <summary>Optional inclusive start timestamp filter.</summary>
    public DateTimeOffset? From { get; init; }

    /// <summary>Optional inclusive end timestamp filter.</summary>
    public DateTimeOffset? To { get; init; }

    /// <summary>Optional maximum number of events to return.</summary>
    public int? PageSize { get; init; }
}

/// <summary>Page of operational timeline events and partial-source diagnostics.</summary>
public sealed record OperateEventPageResponse
{
    /// <summary>Evidence freshness and completeness posture for the event page.</summary>
    [JsonPropertyName("evidencePosture")]
    public OpsEvidencePosture? EvidencePosture { get; init; }

    /// <summary>Operational timeline events matching the query.</summary>
    [JsonPropertyName("items")]
    public IReadOnlyList<OperateEvent> Items { get; init; } = [];

    /// <summary>Whether one or more backing event sources failed during aggregation.</summary>
    [JsonPropertyName("partialResult")]
    public bool PartialResult { get; init; }

    /// <summary>Per-source error descriptions when partial results were returned.</summary>
    [JsonPropertyName("sourceErrors")]
    public IReadOnlyDictionary<string, string>? SourceErrors { get; init; }
}

/// <summary>Single operational timeline event from the admin observability feed.</summary>
public sealed record OperateEvent
{
    /// <summary>Stable event identifier.</summary>
    [JsonPropertyName("eventId")]
    public string EventId { get; init; } = string.Empty;

    /// <summary>Event kind classification.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = string.Empty;

    /// <summary>Event severity level.</summary>
    [JsonPropertyName("severity")]
    public string Severity { get; init; } = string.Empty;

    /// <summary>Timestamp when the event occurred.</summary>
    [JsonPropertyName("occurredAt")]
    public DateTimeOffset OccurredAt { get; init; }

    /// <summary>Short event title.</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    /// <summary>Optional event summary text.</summary>
    [JsonPropertyName("summary")]
    public string? Summary { get; init; }

    /// <summary>Associated service identifier, if any.</summary>
    [JsonPropertyName("serviceId")]
    public string? ServiceId { get; init; }

    /// <summary>Associated numeric layer identifier, if any.</summary>
    [JsonPropertyName("layerId")]
    public int? LayerId { get; init; }

    /// <summary>Associated feature object identifier, if any.</summary>
    [JsonPropertyName("objectId")]
    public long? ObjectId { get; init; }

    /// <summary>Actor associated with the event, if any.</summary>
    [JsonPropertyName("actor")]
    public string? Actor { get; init; }

    /// <summary>Request correlation identifier, if any.</summary>
    [JsonPropertyName("correlationId")]
    public string? CorrelationId { get; init; }

    /// <summary>Distributed trace identifier, if any.</summary>
    [JsonPropertyName("traceId")]
    public string? TraceId { get; init; }

    /// <summary>HTTP request identifier, if any.</summary>
    [JsonPropertyName("requestId")]
    public string? RequestId { get; init; }

    /// <summary>Associated operation identifier, if any.</summary>
    [JsonPropertyName("operationId")]
    public string? OperationId { get; init; }

    /// <summary>Associated release identifier, if any.</summary>
    [JsonPropertyName("releaseId")]
    public string? ReleaseId { get; init; }

    /// <summary>Server replica identifier, if any.</summary>
    [JsonPropertyName("replicaId")]
    public string? ReplicaId { get; init; }

    /// <summary>Associated change-set identifier, if any.</summary>
    [JsonPropertyName("changeSetId")]
    public string? ChangeSetId { get; init; }

    /// <summary>Associated resource reference, if any.</summary>
    [JsonPropertyName("resourceRef")]
    public string? ResourceRef { get; init; }

    /// <summary>External observability provider links associated with the event.</summary>
    [JsonPropertyName("providerLinks")]
    public IReadOnlyList<OperateProviderLink>? ProviderLinks { get; init; }

    /// <summary>Optional serialized JSON details payload.</summary>
    [JsonPropertyName("detailsJson")]
    public string? DetailsJson { get; init; }
}

/// <summary>External observability link attached to an operational timeline event.</summary>
public sealed record OperateProviderLink
{
    /// <summary>Telemetry provider name.</summary>
    [JsonPropertyName("provider")]
    public string Provider { get; init; } = string.Empty;

    /// <summary>Operator-facing link label.</summary>
    [JsonPropertyName("label")]
    public string Label { get; init; } = string.Empty;

    /// <summary>Target URL in the external provider.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "The operate event JSON contract represents provider link URLs as strings.")]
    [JsonPropertyName("url")]
    public string Url { get; init; } = string.Empty;
}
