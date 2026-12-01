// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Scans a supported source environment and returns the migration source inventory artifact.</summary>
    public async Task<MigrationSourceInventoryArtifact> ScanMigrationSourceAsync(
        MigrationInventoryScanRequest request,
        bool exportJson = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.Equals(request.ArtifactSet, "all", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "artifactSet 'all' returns inventory, manifest, and parity evidence. Use the ScanMigrationSourceAsync overload that returns MigrationScanArtifactSet.",
                nameof(request));
        }

        var query = exportJson ? BuildQuery(("export", "json")) : string.Empty;
        var data = await PostRawAsync(
            $"{ApiPrefix}/import/scan{query}",
            request,
            HonuaAdminJsonContext.Default.MigrationInventoryScanRequest,
            HonuaAdminJsonContext.Default.MigrationSourceInventoryArtifact,
            cancellationToken).ConfigureAwait(false);

        return data ?? throw new HonuaAdminOperationException("Server returned null migration inventory artifact.", "ScanMigrationSource");
    }

    /// <summary>Scans a supported source with artifactSet 'all' and returns the inventory, manifest, and parity evidence.</summary>
    public async Task<MigrationScanArtifactSet> ScanMigrationSourceAsync(
        MigrationInventoryScanRequest request,
        string artifactSet,
        bool exportJson = false,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(artifactSet);
        if (!string.Equals(artifactSet, "all", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Only artifactSet 'all' returns the migration scan manifest envelope.", nameof(artifactSet));
        }

        if (request.ArtifactSet is not null &&
            !string.Equals(request.ArtifactSet, "all", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                "Request artifactSet must be 'all' or unset when requesting the scan manifest envelope.",
                nameof(request));
        }

        var scanRequest = request with { ArtifactSet = "all" };
        var query = exportJson ? BuildQuery(("export", "json")) : string.Empty;
        var data = await PostRawAsync(
            $"{ApiPrefix}/import/scan{query}",
            scanRequest,
            HonuaAdminJsonContext.Default.MigrationInventoryScanRequest,
            HonuaAdminJsonContext.Default.MigrationScanArtifactSet,
            cancellationToken).ConfigureAwait(false);

        return data ?? throw new HonuaAdminOperationException("Server returned null migration scan artifact set.", "ScanMigrationSource");
    }

    /// <summary>Starts an ordered, resumable multi-layer batch migration run.</summary>
    public async Task<MigrationBatchResponse> StartMigrationBatchAsync(
        MigrationBatchStartRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        using var content = JsonContent.Create(request, HonuaAdminJsonContext.Default.MigrationBatchStartRequest);
        using var response = await _http.PostAsync(
            CreateRequestUri($"{ApiPrefix}/import/migrations/"),
            content,
            cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw CreateMigrationBatchFailure(response, body);
        }

        var data = JsonSerializer.Deserialize(body, HonuaAdminJsonContext.Default.MigrationBatchResponse);
        return data ?? throw new HonuaAdminOperationException("Server returned null batch response.", "StartMigrationBatch");
    }

    private static HonuaAdminApiException CreateMigrationBatchFailure(HttpResponseMessage response, string body)
    {
        string? refusal = null;
        MigrationConstructAccountingReport? accounting = null;
        if (response.StatusCode == HttpStatusCode.UnprocessableEntity && !string.IsNullOrWhiteSpace(body))
        {
            (refusal, accounting) = TryParseMigrationBatchRefusal(body);
        }

        var message = !string.IsNullOrWhiteSpace(refusal)
            ? refusal
            : AdminHttpHelper.TryExtractErrorMessage(body)
                ?? response.ReasonPhrase
                ?? "Request failed";

        return new HonuaAdminApiException(
            response.StatusCode,
            message,
            body,
            HonuaFailureReceiptFactory.FromHttpResponse(response, body),
            accounting);
    }

    private static (string? Error, MigrationConstructAccountingReport? Accounting) TryParseMigrationBatchRefusal(string body)
    {
        try
        {
            var refused = JsonSerializer.Deserialize(body, HonuaAdminJsonContext.Default.MigrationBatchRefusedResponse);
            return (refused?.Error, refused?.ConstructAccounting);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    /// <summary>Gets the rolled-up status and per-child progress of a batch migration run.</summary>
    public async Task<MigrationBatchResponse> GetMigrationBatchAsync(
        string batchId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(batchId);

        var data = await GetRawAsync(
            $"{ApiPrefix}/import/migrations/{HonuaPathSegment.Escape(batchId, nameof(batchId))}",
            HonuaAdminJsonContext.Default.MigrationBatchResponse,
            cancellationToken).ConfigureAwait(false);

        return data ?? throw new HonuaAdminOperationException("Server returned null batch response.", "GetMigrationBatch");
    }

    /// <summary>Lists migration runs, most recent first.</summary>
    public async Task<MigrationRunListResponse> ListMigrationRunsAsync(
        MigrationRunListQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var q = BuildQuery(
            ("limit", query?.Limit?.ToString(CultureInfo.InvariantCulture)),
            ("offset", query?.Offset?.ToString(CultureInfo.InvariantCulture)),
            ("sourceKind", query?.SourceKind),
            ("status", query?.Status));

        var data = await GetRawAsync(
            $"{ApiPrefix}/migration/runs/{q}",
            HonuaAdminJsonContext.Default.MigrationRunListResponse,
            cancellationToken).ConfigureAwait(false);

        return data ?? throw new HonuaAdminOperationException("Server returned null migration run list.", "ListMigrationRuns");
    }

    /// <summary>Gets a single migration run by identifier.</summary>
    public async Task<MigrationRunDto> GetMigrationRunAsync(
        string runId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        var data = await GetRawAsync(
            $"{ApiPrefix}/migration/runs/{HonuaPathSegment.Escape(runId, nameof(runId))}",
            HonuaAdminJsonContext.Default.MigrationRunDto,
            cancellationToken).ConfigureAwait(false);

        return data ?? throw new HonuaAdminOperationException("Server returned null migration run.", "GetMigrationRun");
    }

    /// <summary>Marks a running migration run as cancelled.</summary>
    public async Task<MigrationRunDto> CancelMigrationRunAsync(
        string runId,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        var data = await PostRawAsync(
            $"{ApiPrefix}/migration/runs/{HonuaPathSegment.Escape(runId, nameof(runId))}/cancel",
            new MigrationRunCancelApiRequest { Reason = reason },
            HonuaAdminJsonContext.Default.MigrationRunCancelApiRequest,
            HonuaAdminJsonContext.Default.MigrationRunDto,
            cancellationToken).ConfigureAwait(false);

        return data ?? throw new HonuaAdminOperationException("Server returned null migration run.", "CancelMigrationRun");
    }

    /// <summary>Downloads the raw JSON evidence pack recorded for a migration run.</summary>
    public async Task<MigrationRunArtifactDownload> GetMigrationRunEvidencePackAsync(
        string runId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        return await GetRawTextAsync(
            $"{ApiPrefix}/migration/runs/{HonuaPathSegment.Escape(runId, nameof(runId))}/evidence-pack",
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Downloads and parses the signed reconciliation scorecard recorded for a migration run.</summary>
    public async Task<MigrationReconciliationScorecard> GetMigrationRunReconciliationScorecardAsync(
        string runId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runId);

        var data = await GetRawAsync(
            $"{ApiPrefix}/migration/runs/{HonuaPathSegment.Escape(runId, nameof(runId))}/scorecard",
            HonuaAdminJsonContext.Default.MigrationReconciliationScorecard,
            cancellationToken).ConfigureAwait(false);

        return data ?? throw new HonuaAdminOperationException("Server returned null reconciliation scorecard.", "GetMigrationRunReconciliationScorecard");
    }
}
