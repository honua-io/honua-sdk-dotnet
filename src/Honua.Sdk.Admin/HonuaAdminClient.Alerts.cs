// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization.Metadata;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    private const string IdempotencyKeyHeader = "Idempotency-Key";

    /// <summary>Lists alert zones, optionally filtered by service identifier.</summary>
    public async Task<IReadOnlyList<AlertZoneResponse>> ListAlertZonesAsync(string? serviceId = null, CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(("serviceId", serviceId));
        var data = await GetAsync<AlertZoneResponse[]>(
            $"{ApiPrefix}/alerts/zones{query}",
            HonuaAdminJsonContext.Default.ApiResponseAlertZoneResponseArray,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned no data.", "ListAlertZones");
    }

    /// <summary>Gets a single alert zone by identifier.</summary>
    public async Task<AlertZoneResponse> GetAlertZoneAsync(long zoneId, CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<AlertZoneResponse>(
            $"{ApiPrefix}/alerts/zones/{zoneId}",
            HonuaAdminJsonContext.Default.ApiResponseAlertZoneResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null alert zone.", "GetAlertZone");
    }

    /// <summary>Creates an alert zone.</summary>
    public async Task<AlertZoneResponse> CreateAlertZoneAsync(AlertZoneRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostAsync<AlertZoneResponse>(
            $"{ApiPrefix}/alerts/zones",
            request,
            HonuaAdminJsonContext.Default.AlertZoneRequest,
            HonuaAdminJsonContext.Default.ApiResponseAlertZoneResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null alert zone.", "CreateAlertZone");
    }

    /// <summary>Updates an existing alert zone.</summary>
    public async Task<AlertZoneResponse> UpdateAlertZoneAsync(long zoneId, AlertZoneRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PutAsync<AlertZoneResponse>(
            $"{ApiPrefix}/alerts/zones/{zoneId}",
            request,
            HonuaAdminJsonContext.Default.AlertZoneRequest,
            HonuaAdminJsonContext.Default.ApiResponseAlertZoneResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null alert zone.", "UpdateAlertZone");
    }

    /// <summary>Deletes an alert zone.</summary>
    public Task DeleteAlertZoneAsync(long zoneId, CancellationToken cancellationToken = default)
        => DeleteEnvelopeAsync($"{ApiPrefix}/alerts/zones/{zoneId}", cancellationToken);

    /// <summary>Lists alert rules, optionally filtered by service and layer identifiers.</summary>
    public async Task<IReadOnlyList<AlertRuleResponse>> ListAlertRulesAsync(string? serviceId = null, int? layerId = null, CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(
            ("serviceId", serviceId),
            ("layerId", layerId?.ToString(CultureInfo.InvariantCulture)));
        var data = await GetAsync<AlertRuleResponse[]>(
            $"{ApiPrefix}/alerts/rules{query}",
            HonuaAdminJsonContext.Default.ApiResponseAlertRuleResponseArray,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned no data.", "ListAlertRules");
    }

    /// <summary>Gets a single alert rule by identifier.</summary>
    public async Task<AlertRuleResponse> GetAlertRuleAsync(long ruleId, CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<AlertRuleResponse>(
            $"{ApiPrefix}/alerts/rules/{ruleId}",
            HonuaAdminJsonContext.Default.ApiResponseAlertRuleResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null alert rule.", "GetAlertRule");
    }

    /// <summary>Creates an alert rule.</summary>
    public async Task<AlertRuleResponse> CreateAlertRuleAsync(AlertRuleRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PostAsync<AlertRuleResponse>(
            $"{ApiPrefix}/alerts/rules",
            request,
            HonuaAdminJsonContext.Default.AlertRuleRequest,
            HonuaAdminJsonContext.Default.ApiResponseAlertRuleResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null alert rule.", "CreateAlertRule");
    }

    /// <summary>Validates and tests an alert rule draft against delivery channels.</summary>
    public async Task<AlertRuleTestResponse> TestAlertRuleAsync(AlertRuleTestRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var post = CreateReadingPost(
            $"{ApiPrefix}/alerts/rules/test",
            JsonContent.Create(request, HonuaAdminJsonContext.Default.AlertRuleTestRequest));
        var data = await SendEnvelopeAsync(post, HonuaAdminJsonContext.Default.ApiResponseAlertRuleTestResponse, cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null alert rule test result.", "TestAlertRule");
    }

    /// <summary>Updates an existing alert rule.</summary>
    public async Task<AlertRuleResponse> UpdateAlertRuleAsync(long ruleId, AlertRuleRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PutAsync<AlertRuleResponse>(
            $"{ApiPrefix}/alerts/rules/{ruleId}",
            request,
            HonuaAdminJsonContext.Default.AlertRuleRequest,
            HonuaAdminJsonContext.Default.ApiResponseAlertRuleResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null alert rule.", "UpdateAlertRule");
    }

    /// <summary>Enables or disables an existing alert rule.</summary>
    public async Task<AlertRuleResponse> SetAlertRuleEnabledAsync(long ruleId, AlertRuleEnabledRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var data = await PutAsync<AlertRuleResponse>(
            $"{ApiPrefix}/alerts/rules/{ruleId}/enabled",
            request,
            HonuaAdminJsonContext.Default.AlertRuleEnabledRequest,
            HonuaAdminJsonContext.Default.ApiResponseAlertRuleResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null alert rule.", "SetAlertRuleEnabled");
    }

    /// <summary>Gets operational delivery and trigger health for an alert rule.</summary>
    public async Task<AlertRuleHealthResponse> GetAlertRuleHealthAsync(long ruleId, CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<AlertRuleHealthResponse>(
            $"{ApiPrefix}/alerts/rules/{ruleId}/health",
            HonuaAdminJsonContext.Default.ApiResponseAlertRuleHealthResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null alert rule health.", "GetAlertRuleHealth");
    }

    /// <summary>Lists paginated trigger events recorded for an alert rule.</summary>
    public async Task<AlertRuleEventPageResponse> ListAlertRuleEventsAsync(long ruleId, AlertRuleEventsQuery? query = null, CancellationToken cancellationToken = default)
    {
        var qs = BuildQuery(
            ("status", query?.Status),
            ("limit", query?.Limit?.ToString(CultureInfo.InvariantCulture)),
            ("before", query?.Before));
        var data = await GetAsync<AlertRuleEventPageResponse>(
            $"{ApiPrefix}/alerts/rules/{ruleId}/events{qs}",
            HonuaAdminJsonContext.Default.ApiResponseAlertRuleEventPageResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null alert rule events page.", "ListAlertRuleEvents");
    }

    /// <summary>Deletes an alert rule.</summary>
    public Task DeleteAlertRuleAsync(long ruleId, CancellationToken cancellationToken = default)
        => DeleteEnvelopeAsync($"{ApiPrefix}/alerts/rules/{ruleId}", cancellationToken);

    /// <summary>Lists observability alert events with optional filtering and cursor pagination.</summary>
    public async Task<ObservabilityAlertEventPageResponse> ListObservabilityAlertsAsync(
        ObservabilityAlertsQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var qs = BuildObservabilityAlertsQuery(query);
        var data = await GetRawAsync<ObservabilityAlertEventPageResponse>(
            $"{ApiPrefix}/observability/alerts{qs}",
            HonuaAdminJsonContext.Default.ObservabilityAlertEventPageResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null observability alerts page.", "ListObservabilityAlerts");
    }

    /// <summary>Gets a single observability alert event by identifier.</summary>
    public async Task<ObservabilityAlertEventResponse> GetObservabilityAlertAsync(long eventId, CancellationToken cancellationToken = default)
    {
        var data = await GetRawAsync<ObservabilityAlertEventResponse>(
            $"{ApiPrefix}/observability/alerts/{eventId}",
            HonuaAdminJsonContext.Default.ObservabilityAlertEventResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null observability alert event.", "GetObservabilityAlert");
    }

    /// <summary>Acknowledges an observability alert event.</summary>
    public Task<ObservabilityAlertEventResponse> AcknowledgeObservabilityAlertAsync(
        long eventId,
        ObservabilityAlertActionRequest? request = null,
        CancellationToken cancellationToken = default)
        => PostObservabilityAlertLifecycleAsync(
            new ObservabilityLifecyclePost<ObservabilityAlertActionRequest>(
                $"{ApiPrefix}/observability/alerts/{eventId}/acknowledge",
                request ?? new ObservabilityAlertActionRequest(),
                HonuaAdminJsonContext.Default.ObservabilityAlertActionRequest,
                request?.IdempotencyKey,
                "AcknowledgeObservabilityAlert"),
            cancellationToken);

    /// <summary>Suppresses an observability alert event until a future timestamp.</summary>
    public Task<ObservabilityAlertEventResponse> SuppressObservabilityAlertAsync(
        long eventId,
        ObservabilityAlertSuppressRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return PostObservabilityAlertLifecycleAsync(
            new ObservabilityLifecyclePost<ObservabilityAlertSuppressRequest>(
                $"{ApiPrefix}/observability/alerts/{eventId}/suppress",
                request,
                HonuaAdminJsonContext.Default.ObservabilityAlertSuppressRequest,
                request.IdempotencyKey,
                "SuppressObservabilityAlert"),
            cancellationToken);
    }

    /// <summary>Resolves an observability alert event.</summary>
    public Task<ObservabilityAlertEventResponse> ResolveObservabilityAlertAsync(
        long eventId,
        ObservabilityAlertActionRequest? request = null,
        CancellationToken cancellationToken = default)
        => PostObservabilityAlertLifecycleAsync(
            new ObservabilityLifecyclePost<ObservabilityAlertActionRequest>(
                $"{ApiPrefix}/observability/alerts/{eventId}/resolve",
                request ?? new ObservabilityAlertActionRequest(),
                HonuaAdminJsonContext.Default.ObservabilityAlertActionRequest,
                request?.IdempotencyKey,
                "ResolveObservabilityAlert"),
            cancellationToken);

    private async Task<ObservabilityAlertEventResponse> PostObservabilityAlertLifecycleAsync<TRequest>(
        ObservabilityLifecyclePost<TRequest> spec,
        CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, CreateRequestUri(spec.Url))
        {
            Content = JsonContent.Create(spec.Payload, spec.TypeInfo),
        };
        if (!string.IsNullOrWhiteSpace(spec.IdempotencyKey))
        {
            message.Headers.TryAddWithoutValidation(IdempotencyKeyHeader, spec.IdempotencyKey.Trim());
        }

        var data = await SendRawJsonAsync(
            message,
            HonuaAdminJsonContext.Default.ObservabilityAlertEventResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null observability alert event.", spec.Operation);
    }

    private readonly record struct ObservabilityLifecyclePost<TRequest>(
        string Url,
        TRequest Payload,
        JsonTypeInfo<TRequest> TypeInfo,
        string? IdempotencyKey,
        string Operation);

    private static string BuildObservabilityAlertsQuery(ObservabilityAlertsQuery? query)
    {
        if (query is null)
        {
            return string.Empty;
        }

        return BuildQuery(
            ("from", query.From?.ToString("O", CultureInfo.InvariantCulture)),
            ("to", query.To?.ToString("O", CultureInfo.InvariantCulture)),
            ("serviceId", query.ServiceId),
            ("layerId", query.LayerId?.ToString(CultureInfo.InvariantCulture)),
            ("objectId", query.ObjectId?.ToString(CultureInfo.InvariantCulture)),
            ("ruleId", query.RuleId?.ToString(CultureInfo.InvariantCulture)),
            ("severity", JoinFilterValues(query.Severities)),
            ("incidentStatus", JoinFilterValues(query.IncidentStatuses)),
            ("lifecycleStatus", JoinFilterValues(query.LifecycleStatuses)),
            ("pageSize", query.PageSize?.ToString(CultureInfo.InvariantCulture)),
            ("cursor", query.Cursor));
    }

    private static string? JoinFilterValues(IReadOnlyList<string>? values)
    {
        if (values is null || values.Count == 0)
        {
            return null;
        }

        var filtered = values.Where(static value => !string.IsNullOrWhiteSpace(value)).Select(static value => value.Trim()).ToArray();
        return filtered.Length == 0 ? null : string.Join(',', filtered);
    }
}
