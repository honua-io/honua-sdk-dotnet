// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Gets recent server error entries.</summary>
    public async Task<IReadOnlyList<RecentError>> GetRecentErrorsAsync(int? limit = null, CancellationToken cancellationToken = default)
        => (await GetRecentErrorsResponseAsync(limit, cancellationToken).ConfigureAwait(false)).Errors;

    /// <summary>Gets the recent server errors response envelope.</summary>
    public async Task<RecentErrorsResponse> GetRecentErrorsResponseAsync(int? limit = null, CancellationToken cancellationToken = default)
    {
        var query = BuildQuery(("limit", limit?.ToString(CultureInfo.InvariantCulture)));
        var data = await GetRawAsync<RecentErrorsResponse>(
            $"{ApiPrefix}/observability/errors{query}",
            HonuaAdminJsonContext.Default.RecentErrorsResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null recent errors response.", "GetRecentErrors");
    }

    /// <summary>Gets the current server telemetry status.</summary>
    public async Task<TelemetryStatus> GetTelemetryStatusAsync(CancellationToken cancellationToken = default)
    {
        var data = await GetRawAsync<TelemetryStatus>(
            $"{ApiPrefix}/observability/telemetry",
            HonuaAdminJsonContext.Default.TelemetryStatus,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null telemetry status.", "GetTelemetryStatus");
    }

    /// <summary>Gets the current database migration observability status.</summary>
    public async Task<MigrationStatus> GetMigrationStatusAsync(CancellationToken cancellationToken = default)
    {
        var data = await GetRawAsync<MigrationStatus>(
            $"{ApiPrefix}/observability/migrations",
            HonuaAdminJsonContext.Default.MigrationStatus,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null migration status.", "GetMigrationStatus");
    }
}
