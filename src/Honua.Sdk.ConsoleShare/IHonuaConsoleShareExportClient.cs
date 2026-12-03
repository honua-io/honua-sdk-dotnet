// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Console.Share;

namespace Honua.Sdk.ConsoleShare;

/// <summary>
/// Client for the Console Share export-definition, export-run, and Share-traffic
/// admin surface. Wraps the server APIs under <c>/api/v1/admin/share</c>.
/// </summary>
public interface IHonuaConsoleShareExportClient
{
    /// <summary>
    /// Lists scheduled Share export definitions.
    /// Maps to <c>GET /api/v1/admin/share/exports</c>.
    /// </summary>
    Task<HonuaShareExportDefinitionPage> ListExportDefinitionsAsync(HonuaShareExportDefinitionQuery? query = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a scheduled Share export definition.
    /// Maps to <c>POST /api/v1/admin/share/exports</c>.
    /// </summary>
    Task<HonuaShareExportDefinition> CreateExportDefinitionAsync(HonuaShareExportDefinitionRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a scheduled Share export definition.
    /// Maps to <c>GET /api/v1/admin/share/exports/{exportId}</c>.
    /// </summary>
    Task<HonuaShareExportDefinition> GetExportDefinitionAsync(string exportId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces a scheduled Share export definition.
    /// Maps to <c>PUT /api/v1/admin/share/exports/{exportId}</c>.
    /// </summary>
    Task<HonuaShareExportDefinition> UpdateExportDefinitionAsync(string exportId, HonuaShareExportDefinitionRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a scheduled Share export definition and its run history.
    /// Maps to <c>DELETE /api/v1/admin/share/exports/{exportId}</c>.
    /// </summary>
    Task DeleteExportDefinitionAsync(string exportId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Manually triggers a Share export run.
    /// Maps to <c>POST /api/v1/admin/share/exports/{exportId}/trigger</c>.
    /// </summary>
    Task<HonuaShareExportRun> TriggerExportAsync(string exportId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pauses a scheduled Share export definition.
    /// Maps to <c>POST /api/v1/admin/share/exports/{exportId}/pause</c>.
    /// </summary>
    Task<HonuaShareExportDefinition> PauseExportAsync(string exportId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Resumes a scheduled Share export definition.
    /// Maps to <c>POST /api/v1/admin/share/exports/{exportId}/resume</c>.
    /// </summary>
    Task<HonuaShareExportDefinition> ResumeExportAsync(string exportId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists Share export run history for a definition.
    /// Maps to <c>GET /api/v1/admin/share/exports/{exportId}/runs</c>.
    /// </summary>
    Task<HonuaShareExportRunPage> ListExportRunsAsync(string exportId, string? cursor = null, int? limit = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves a single Share export run.
    /// Maps to <c>GET /api/v1/admin/share/exports/{exportId}/runs/{runId}</c>.
    /// </summary>
    Task<HonuaShareExportRun> GetExportRunAsync(string exportId, string runId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the aggregate Share traffic summary.
    /// Maps to <c>GET /api/v1/admin/share/traffic</c>.
    /// </summary>
    Task<HonuaShareTrafficSummary> GetTrafficSummaryAsync(HonuaShareTrafficQuery? query = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the aggregate Share traffic time series.
    /// Maps to <c>GET /api/v1/admin/share/traffic/series</c>.
    /// </summary>
    Task<HonuaShareTrafficSeries> GetTrafficSeriesAsync(HonuaShareTrafficQuery? query = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the per-item Share traffic summary for a service layer.
    /// Maps to <c>GET /api/v1/admin/services/{serviceName}/layers/{layerId}/share/traffic</c>.
    /// </summary>
    Task<HonuaShareTrafficSummary> GetItemTrafficSummaryAsync(string serviceName, int layerId, string? resourceId = null, HonuaShareTrafficQuery? query = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the per-item Share traffic time series for a service layer.
    /// Maps to <c>GET /api/v1/admin/services/{serviceName}/layers/{layerId}/share/traffic/series</c>.
    /// </summary>
    Task<HonuaShareTrafficSeries> GetItemTrafficSeriesAsync(string serviceName, int layerId, string? resourceId = null, HonuaShareTrafficQuery? query = null, CancellationToken cancellationToken = default);
}
