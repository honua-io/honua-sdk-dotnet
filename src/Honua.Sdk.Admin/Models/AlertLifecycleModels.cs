// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Admin.Models;

/// <summary>Request payload for toggling an alert rule's enabled state.</summary>
public sealed record AlertRuleEnabledRequest
{
    /// <summary>Whether the alert rule should be enabled.</summary>
    [JsonPropertyName("enabled")]
    public required bool Enabled { get; init; }
}

/// <summary>Request payload for validating and testing an alert rule draft.</summary>
public sealed record AlertRuleTestRequest
{
    /// <summary>Draft alert rule definition to evaluate.</summary>
    [JsonPropertyName("rule")]
    public required AlertRuleRequest Rule { get; init; }

    /// <summary>Optional draft alert zone definition paired with the rule.</summary>
    [JsonPropertyName("zone")]
    public AlertZoneRequest? Zone { get; init; }
}

/// <summary>Validation and channel readiness result returned by <c>POST /api/v1/admin/alerts/rules/test</c>.</summary>
public sealed class AlertRuleTestResponse
{
    /// <summary>Whether the draft rule passed validation.</summary>
    [JsonPropertyName("isValid")]
    public bool IsValid { get; init; }

    /// <summary>Blocking validation errors, if any.</summary>
    [JsonPropertyName("errors")]
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>Non-blocking validation warnings, if any.</summary>
    [JsonPropertyName("warnings")]
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>Delivery channel readiness breakdown for the rule.</summary>
    [JsonPropertyName("deliveryChannels")]
    public IReadOnlyList<AlertChannelValidationResponse> DeliveryChannels { get; init; } = [];

    /// <summary>UTC timestamp when the rule draft was evaluated.</summary>
    [JsonPropertyName("evaluatedAt")]
    public DateTimeOffset EvaluatedAt { get; init; }
}

/// <summary>Delivery channel validation entry for an alert rule test.</summary>
public sealed class AlertChannelValidationResponse
{
    /// <summary>Channel identifier (such as <c>webhook</c>, <c>slack</c>, or <c>email</c>).</summary>
    [JsonPropertyName("channel")]
    public string Channel { get; init; } = string.Empty;

    /// <summary>Channel validation status token.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Whether the channel is permitted by the server license and policy.</summary>
    [JsonPropertyName("isAllowed")]
    public bool IsAllowed { get; init; }

    /// <summary>Whether the channel destination is configured on the server.</summary>
    [JsonPropertyName("isConfigured")]
    public bool IsConfigured { get; init; }

    /// <summary>Human-readable status message.</summary>
    [JsonPropertyName("message")]
    public string Message { get; init; } = string.Empty;
}

/// <summary>Operational health snapshot returned by <c>GET /api/v1/admin/alerts/rules/{ruleId}/health</c>.</summary>
public sealed class AlertRuleHealthResponse
{
    /// <summary>Alert rule identifier.</summary>
    [JsonPropertyName("ruleId")]
    public long RuleId { get; init; }

    /// <summary>Timestamp of the last rule evaluation, if any.</summary>
    [JsonPropertyName("lastEvaluatedAt")]
    public DateTimeOffset? LastEvaluatedAt { get; init; }

    /// <summary>Timestamp of the most recent alert trigger, if any.</summary>
    [JsonPropertyName("lastTriggeredAt")]
    public DateTimeOffset? LastTriggeredAt { get; init; }

    /// <summary>Count of active incidents for this rule.</summary>
    [JsonPropertyName("activeIncidentCount")]
    public int ActiveIncidentCount { get; init; }

    /// <summary>Count of recent triggers observed for this rule.</summary>
    [JsonPropertyName("recentTriggerCount")]
    public int RecentTriggerCount { get; init; }

    /// <summary>Number of features currently suppressed by cooldown.</summary>
    [JsonPropertyName("coolingDownFeatureCount")]
    public int CoolingDownFeatureCount { get; init; }

    /// <summary>Earliest upcoming cooldown expiry timestamp, if any.</summary>
    [JsonPropertyName("nextCooldownExpiresAt")]
    public DateTimeOffset? NextCooldownExpiresAt { get; init; }

    /// <summary>Total delivery failure count across channels.</summary>
    [JsonPropertyName("deliveryFailureCount")]
    public int DeliveryFailureCount { get; init; }

    /// <summary>Total dead-lettered delivery count across channels.</summary>
    [JsonPropertyName("deadLetterCount")]
    public int DeadLetterCount { get; init; }

    /// <summary>Linked alert event identifiers.</summary>
    [JsonPropertyName("linkedEventIds")]
    public IReadOnlyList<long> LinkedEventIds { get; init; } = [];

    /// <summary>Per-channel delivery health metrics.</summary>
    [JsonPropertyName("deliveryChannels")]
    public IReadOnlyList<AlertRuleDeliveryHealthResponse> DeliveryChannels { get; init; } = [];

    /// <summary>Most recent trigger events recorded for the rule.</summary>
    [JsonPropertyName("recentTriggers")]
    public IReadOnlyList<AlertRuleRecentTriggerResponse> RecentTriggers { get; init; } = [];
}

/// <summary>Per-channel delivery metrics for an alert rule.</summary>
public sealed class AlertRuleDeliveryHealthResponse
{
    /// <summary>Delivery channel identifier.</summary>
    [JsonPropertyName("channel")]
    public string Channel { get; init; } = string.Empty;

    /// <summary>Current delivery health status token.</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = string.Empty;

    /// <summary>Count of pending deliveries.</summary>
    [JsonPropertyName("pendingCount")]
    public int PendingCount { get; init; }

    /// <summary>Count of deliveries currently processing.</summary>
    [JsonPropertyName("processingCount")]
    public int ProcessingCount { get; init; }

    /// <summary>Count of completed deliveries.</summary>
    [JsonPropertyName("deliveredCount")]
    public int DeliveredCount { get; init; }

    /// <summary>Count of failed delivery attempts.</summary>
    [JsonPropertyName("failedCount")]
    public int FailedCount { get; init; }

    /// <summary>Count of dead-lettered deliveries.</summary>
    [JsonPropertyName("deadLetterCount")]
    public int DeadLetterCount { get; init; }

    /// <summary>Timestamp of the most recent delivery attempt, if any.</summary>
    [JsonPropertyName("lastAttemptAt")]
    public DateTimeOffset? LastAttemptAt { get; init; }

    /// <summary>Timestamp of the most recent successful delivery, if any.</summary>
    [JsonPropertyName("lastDeliveredAt")]
    public DateTimeOffset? LastDeliveredAt { get; init; }

    /// <summary>Most recent delivery error summary, if any.</summary>
    [JsonPropertyName("lastError")]
    public string? LastError { get; init; }
}

/// <summary>Recent alert trigger summary for an alert rule.</summary>
public sealed class AlertRuleRecentTriggerResponse
{
    /// <summary>Alert event identifier.</summary>
    [JsonPropertyName("eventId")]
    public long EventId { get; init; }

    /// <summary>Rule trigger type.</summary>
    [JsonPropertyName("triggerType")]
    public string TriggerType { get; init; } = string.Empty;

    /// <summary>Alert severity level.</summary>
    [JsonPropertyName("severity")]
    public string Severity { get; init; } = string.Empty;

    /// <summary>UTC timestamp when the alert event occurred.</summary>
    [JsonPropertyName("occurredAt")]
    public DateTimeOffset OccurredAt { get; init; }

    /// <summary>Incident status token.</summary>
    [JsonPropertyName("incidentStatus")]
    public string IncidentStatus { get; init; } = string.Empty;

    /// <summary>Lifecycle status token.</summary>
    [JsonPropertyName("lifecycleStatus")]
    public string LifecycleStatus { get; init; } = string.Empty;

    /// <summary>Resource reference associated with the trigger.</summary>
    [JsonPropertyName("resourceRef")]
    public string ResourceRef { get; init; } = string.Empty;
}

/// <summary>Cursor-paginated page of alert events for a specific rule.</summary>
public sealed class AlertRuleEventPageResponse
{
    /// <summary>Alert rule identifier.</summary>
    [JsonPropertyName("ruleId")]
    public long RuleId { get; init; }

    /// <summary>Alert trigger items in this page.</summary>
    [JsonPropertyName("items")]
    public IReadOnlyList<AlertRuleRecentTriggerResponse> Items { get; init; } = [];

    /// <summary>Opaque pagination cursor for fetching the next page, if any.</summary>
    [JsonPropertyName("nextCursor")]
    public string? NextCursor { get; init; }
}

/// <summary>Optional filter parameters for listing alert rule events.</summary>
public sealed record AlertRuleEventsQuery
{
    /// <summary>Optional comma-separated lifecycle status filter.</summary>
    public string? Status { get; init; }

    /// <summary>Optional maximum number of events to return.</summary>
    public int? Limit { get; init; }

    /// <summary>Optional opaque pagination cursor (<c>before</c>).</summary>
    public string? Before { get; init; }
}

/// <summary>Detailed observability alert event returned by <c>/api/v1/admin/observability/alerts</c>.</summary>
public sealed class ObservabilityAlertEventResponse
{
    /// <summary>Unique alert event identifier.</summary>
    [JsonPropertyName("eventId")]
    public long EventId { get; init; }

    /// <summary>Optional originating alert rule identifier.</summary>
    [JsonPropertyName("ruleId")]
    public long? RuleId { get; init; }

    /// <summary>Optional originating alert rule name.</summary>
    [JsonPropertyName("ruleName")]
    public string? RuleName { get; init; }

    /// <summary>Optional originating alert zone identifier.</summary>
    [JsonPropertyName("zoneId")]
    public long? ZoneId { get; init; }

    /// <summary>Service identifier associated with the alert.</summary>
    [JsonPropertyName("serviceId")]
    public string ServiceId { get; init; } = string.Empty;

    /// <summary>Layer identifier associated with the alert.</summary>
    [JsonPropertyName("layerId")]
    public int LayerId { get; init; }

    /// <summary>Feature object identifier associated with the alert.</summary>
    [JsonPropertyName("objectId")]
    public long ObjectId { get; init; }

    /// <summary>Alert trigger type.</summary>
    [JsonPropertyName("triggerType")]
    public string TriggerType { get; init; } = string.Empty;

    /// <summary>Alert severity token.</summary>
    [JsonPropertyName("severity")]
    public string Severity { get; init; } = string.Empty;

    /// <summary>UTC timestamp when the alert occurred.</summary>
    [JsonPropertyName("occurredAt")]
    public DateTimeOffset OccurredAt { get; init; }

    /// <summary>Incident status token.</summary>
    [JsonPropertyName("incidentStatus")]
    public string IncidentStatus { get; init; } = string.Empty;

    /// <summary>Elapsed incident duration in milliseconds.</summary>
    [JsonPropertyName("incidentDurationMs")]
    public long IncidentDurationMs { get; init; }

    /// <summary>Lifecycle status token (such as <c>open</c>, <c>acknowledged</c>, <c>suppressed</c>, or <c>resolved</c>).</summary>
    [JsonPropertyName("lifecycleStatus")]
    public string LifecycleStatus { get; init; } = string.Empty;

    /// <summary>UTC timestamp when acknowledged, if applicable.</summary>
    [JsonPropertyName("acknowledgedAt")]
    public DateTimeOffset? AcknowledgedAt { get; init; }

    /// <summary>Actor who acknowledged the alert, if applicable.</summary>
    [JsonPropertyName("acknowledgedBy")]
    public string? AcknowledgedBy { get; init; }

    /// <summary>UTC expiry timestamp for suppression, if applicable.</summary>
    [JsonPropertyName("suppressedUntil")]
    public DateTimeOffset? SuppressedUntil { get; init; }

    /// <summary>UTC timestamp when resolved, if applicable.</summary>
    [JsonPropertyName("resolvedAt")]
    public DateTimeOffset? ResolvedAt { get; init; }

    /// <summary>Actor who resolved the alert, if applicable.</summary>
    [JsonPropertyName("resolvedBy")]
    public string? ResolvedBy { get; init; }

    /// <summary>Resource reference associated with the alert event.</summary>
    [JsonPropertyName("resourceRef")]
    public string ResourceRef { get; init; } = string.Empty;
}

/// <summary>Cursor-paginated response returned by <c>GET /api/v1/admin/observability/alerts</c>.</summary>
public sealed class ObservabilityAlertEventPageResponse
{
    /// <summary>Evidence posture metadata for this alert query, if supplied.</summary>
    [JsonPropertyName("evidencePosture")]
    public OpsEvidencePosture? EvidencePosture { get; init; }

    /// <summary>Alert events matching the query.</summary>
    [JsonPropertyName("items")]
    public IReadOnlyList<ObservabilityAlertEventResponse> Items { get; init; } = [];

    /// <summary>Opaque cursor for fetching the next page, if any.</summary>
    [JsonPropertyName("nextCursor")]
    public string? NextCursor { get; init; }
}

/// <summary>Filter parameters for querying observability alert events.</summary>
public sealed record ObservabilityAlertsQuery
{
    /// <summary>Optional inclusive start timestamp filter.</summary>
    public DateTimeOffset? From { get; init; }

    /// <summary>Optional inclusive end timestamp filter.</summary>
    public DateTimeOffset? To { get; init; }

    /// <summary>Optional service identifier filter.</summary>
    public string? ServiceId { get; init; }

    /// <summary>Optional layer identifier filter.</summary>
    public int? LayerId { get; init; }

    /// <summary>Optional object identifier filter.</summary>
    public long? ObjectId { get; init; }

    /// <summary>Optional rule identifier filter.</summary>
    public long? RuleId { get; init; }

    /// <summary>Optional severity values filter.</summary>
    public IReadOnlyList<string>? Severities { get; init; }

    /// <summary>Optional incident status values filter.</summary>
    public IReadOnlyList<string>? IncidentStatuses { get; init; }

    /// <summary>Optional lifecycle status values filter.</summary>
    public IReadOnlyList<string>? LifecycleStatuses { get; init; }

    /// <summary>Optional maximum page size.</summary>
    public int? PageSize { get; init; }

    /// <summary>Optional pagination cursor.</summary>
    public string? Cursor { get; init; }
}

/// <summary>Request payload for acknowledging or resolving an observability alert event.</summary>
public sealed record ObservabilityAlertActionRequest
{
    /// <summary>Optional operator note recorded with the lifecycle transition.</summary>
    [JsonPropertyName("note")]
    public string? Note { get; init; }

    /// <summary>Optional client idempotency key sent via the <c>Idempotency-Key</c> header.</summary>
    [JsonIgnore]
    public string? IdempotencyKey { get; init; }
}

/// <summary>Request payload for suppressing an observability alert event.</summary>
public sealed record ObservabilityAlertSuppressRequest
{
    /// <summary>Future UTC timestamp until which the alert remains suppressed.</summary>
    [JsonPropertyName("suppressUntil")]
    public required DateTimeOffset SuppressUntil { get; init; }

    /// <summary>Optional operator note recorded with the suppression.</summary>
    [JsonPropertyName("note")]
    public string? Note { get; init; }

    /// <summary>Optional client idempotency key sent via the <c>Idempotency-Key</c> header.</summary>
    [JsonIgnore]
    public string? IdempotencyKey { get; init; }
}
