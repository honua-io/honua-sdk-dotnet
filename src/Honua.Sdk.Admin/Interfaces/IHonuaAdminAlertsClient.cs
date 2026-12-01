// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>
/// Alert zone and rule management client.
/// </summary>
public interface IHonuaAdminAlertsClient
{
    /// <summary>
    /// Lists alert zones.
    /// </summary>
    Task<IReadOnlyList<AlertZoneResponse>> ListAlertZonesAsync(string? serviceId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an alert zone.
    /// </summary>
    Task<AlertZoneResponse> CreateAlertZoneAsync(AlertZoneRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an alert zone.
    /// </summary>
    Task<AlertZoneResponse> UpdateAlertZoneAsync(long zoneId, AlertZoneRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes an alert zone.
    /// </summary>
    Task DeleteAlertZoneAsync(long zoneId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists alert rules.
    /// </summary>
    Task<IReadOnlyList<AlertRuleResponse>> ListAlertRulesAsync(string? serviceId = null, int? layerId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates an alert rule.
    /// </summary>
    Task<AlertRuleResponse> CreateAlertRuleAsync(AlertRuleRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates an alert rule.
    /// </summary>
    Task<AlertRuleResponse> UpdateAlertRuleAsync(long ruleId, AlertRuleRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes an alert rule.
    /// </summary>
    Task DeleteAlertRuleAsync(long ruleId, CancellationToken cancellationToken = default);

    /// <summary>Gets a single alert zone by identifier.</summary>
    Task<AlertZoneResponse> GetAlertZoneAsync(long zoneId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for alert management.");

    /// <summary>Gets a single alert rule by identifier.</summary>
    Task<AlertRuleResponse> GetAlertRuleAsync(long ruleId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for alert management.");

    /// <summary>Validates and tests an alert rule draft against delivery channels.</summary>
    Task<AlertRuleTestResponse> TestAlertRuleAsync(AlertRuleTestRequest request, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for alert management.");

    /// <summary>Enables or disables an existing alert rule.</summary>
    Task<AlertRuleResponse> SetAlertRuleEnabledAsync(long ruleId, AlertRuleEnabledRequest request, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for alert management.");

    /// <summary>Gets operational delivery and trigger health for an alert rule.</summary>
    Task<AlertRuleHealthResponse> GetAlertRuleHealthAsync(long ruleId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for alert management.");

    /// <summary>Lists paginated trigger events recorded for an alert rule.</summary>
    Task<AlertRuleEventPageResponse> ListAlertRuleEventsAsync(long ruleId, AlertRuleEventsQuery? query = null, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for alert management.");

    /// <summary>Lists observability alert events with optional filtering and cursor pagination.</summary>
    Task<ObservabilityAlertEventPageResponse> ListObservabilityAlertsAsync(ObservabilityAlertsQuery? query = null, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for alert management.");

    /// <summary>Gets a single observability alert event by identifier.</summary>
    Task<ObservabilityAlertEventResponse> GetObservabilityAlertAsync(long eventId, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for alert management.");

    /// <summary>Acknowledges an observability alert event.</summary>
    Task<ObservabilityAlertEventResponse> AcknowledgeObservabilityAlertAsync(long eventId, ObservabilityAlertActionRequest? request = null, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for alert management.");

    /// <summary>Suppresses an observability alert event until a future timestamp.</summary>
    Task<ObservabilityAlertEventResponse> SuppressObservabilityAlertAsync(long eventId, ObservabilityAlertSuppressRequest request, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for alert management.");

    /// <summary>Resolves an observability alert event.</summary>
    Task<ObservabilityAlertEventResponse> ResolveObservabilityAlertAsync(long eventId, ObservabilityAlertActionRequest? request = null, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("Use HonuaAdminClient for alert management.");
}
