// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Lists alert zones, optionally filtered by service identifier.</summary>
    public async Task<IReadOnlyList<AlertZoneResponse>> ListAlertZonesAsync(string? serviceId = null, CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(("serviceId", serviceId));
        var data = await GetAsync<AlertZoneResponse[]>(
            $"{ApiPrefix}/alerts/zones{query}",
            HonuaAdminJsonContext.Default.ApiResponseAlertZoneResponseArray,
            cancellationToken).ConfigureAwait(false);
        return data ?? [];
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
        return data ?? throw new HonuaAdminOperationException("Server returned null alert zone.", "CreateAlertZone");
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
        return data ?? throw new HonuaAdminOperationException("Server returned null alert zone.", "UpdateAlertZone");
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
        return data ?? [];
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
        return data ?? throw new HonuaAdminOperationException("Server returned null alert rule.", "CreateAlertRule");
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
        return data ?? throw new HonuaAdminOperationException("Server returned null alert rule.", "UpdateAlertRule");
    }

    /// <summary>Deletes an alert rule.</summary>
    public Task DeleteAlertRuleAsync(long ruleId, CancellationToken cancellationToken = default)
        => DeleteEnvelopeAsync($"{ApiPrefix}/alerts/rules/{ruleId}", cancellationToken);
}
