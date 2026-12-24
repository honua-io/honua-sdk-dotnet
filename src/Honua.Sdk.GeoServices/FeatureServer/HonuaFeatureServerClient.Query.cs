// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.Geometry.Vector;

namespace Honua.Sdk.GeoServices.FeatureServer;

public sealed partial class HonuaFeatureServerClient
{
    /// <summary>Executes a feature query against the specified FeatureServer layer.</summary>
    public async Task<FeatureServerQueryResponse> QueryAsync(
        string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);

        // GeoJSON has no form for these answers, so servers refuse it for them.
        if (query.ReturnCountOnly is true || query.ReturnIdsOnly is true || query.ReturnExtentOnly is true)
        {
            query = query with { Format = FeatureServerFormat.Json };
        }

        var body = await ExecuteQueryAsync(serviceId, layerId, BuildQueryParams(query), cancellationToken).ConfigureAwait(false);
        return query.Format is FeatureServerFormat.GeoJson
            ? GeoServicesHttp.Json.Read(body, FeatureServerJsonContext.Default.GeoJsonQueryDocument, "GeoJSON query response").ToQueryResponse()
            : DeserializeQueryResponse(body);
    }

    /// <summary>Queries the total matching feature count for the specified FeatureServer layer.</summary>
    public async Task<long> QueryCountAsync(
        string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);

        var parameters = BuildQueryParams(query with { Format = FeatureServerFormat.Json });
        parameters.Add(("returnCountOnly", "true"));

        var body = await ExecuteQueryAsync(serviceId, layerId, parameters, cancellationToken).ConfigureAwait(false);
        var response = DeserializeQueryResponse(body);
        return response.Count
            ?? throw GeoServicesHttp.Json.Invalid("FeatureServer count response did not contain a count.", body);
    }

    /// <summary>Queries only matching object IDs for the specified FeatureServer layer.</summary>
    public async Task<IReadOnlyList<long>> QueryIdsAsync(
        string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);

        var idQuery = query with { ReturnIdsOnly = true, MaxPages = query.ResultRecordCount is null ? null : 1 };
        var objectIds = new List<long>();
        await foreach (var page in ReadPagesAsync(serviceId, layerId, idQuery, cancellationToken).ConfigureAwait(false))
        {
            objectIds.AddRange(page.ObjectIds ?? []);
        }

        return objectIds;
    }

    /// <summary>Queries the bounding extent of matching features for the specified FeatureServer layer.</summary>
    public async Task<FeatureServerExtent> QueryExtentAsync(
        string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);

        var parameters = BuildQueryParams(query with { Format = FeatureServerFormat.Json });
        parameters.Add(("returnExtentOnly", "true"));

        var body = await ExecuteQueryAsync(serviceId, layerId, parameters, cancellationToken).ConfigureAwait(false);
        var response = DeserializeQueryResponse(body);
        return response.Extent
            ?? throw GeoServicesHttp.Json.Invalid("Server did not return extent.", body);
    }

    /// <summary>Streams every query page by advancing the result offset, up to <see cref="FeatureServerQueryParams.MaxPages"/>.</summary>
    public IAsyncEnumerable<FeatureServerQueryResponse> QueryPagesAsync(
        string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);
        return ReadPagesAsync(serviceId, layerId, query, cancellationToken);
    }

    private async IAsyncEnumerable<FeatureServerQueryResponse> ReadPagesAsync(
        string serviceId, int layerId, FeatureServerQueryParams query,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var returnedObjectIds = new HashSet<string>(StringComparer.Ordinal);
        FeatureServerQueryResponse? previousPage = null;
        var pages = LinkPager.ReadPagesAsync<FeatureServerQueryResponse, FeatureServerQueryParams>(
            query, ReadPageAsync, query.MaxPages, cancellationToken);
        await foreach (var page in pages.ConfigureAwait(false))
        {
            var repeatsTheKnownEnd = previousPage is { ExceededTransferLimit: false } && GetReturnedPageCount(page, query) == 0;
            previousPage = page;
            if (!repeatsTheKnownEnd)
            {
                yield return page;
            }
        }

        async Task<LinkedPage<FeatureServerQueryResponse, FeatureServerQueryParams>> ReadPageAsync(
            FeatureServerQueryParams pageQuery, CancellationToken token)
        {
            var page = await QueryAsync(serviceId, layerId, pageQuery, token).ConfigureAwait(false);
            var objectIds = ReadPageObjectIds(page, pageQuery);
            var repeatsPreviousPage = objectIds is null && previousPage is { ExceededTransferLimit: false } && HaveSameRows(page, previousPage);
            if (repeatsPreviousPage || objectIds?.Any(objectId => !returnedObjectIds.Add(objectId)) is true)
            {
                throw CreateRepeatedRowsFailure(pageQuery);
            }

            var rowCount = GetReturnedPageCount(page, pageQuery);
            var mayHaveUnannouncedRows = rowCount > 0 && ReturnsRowsInPages(pageQuery) && !HasEverySelectedRow(pageQuery, returnedObjectIds);
            return new(page, rowCount, page.ExceededTransferLimit || mayHaveUnannouncedRows
                ? () => pageQuery with { ResultOffset = checked((pageQuery.ResultOffset ?? 0) + rowCount) }
                : null);
        }
    }

    // A server may cap a page of rows without saying so. It ignores the offset of the other answers, so asking again would repeat them.
    private static bool ReturnsRowsInPages(FeatureServerQueryParams query)
        => query.ReturnIdsOnly is not true && query.ReturnCountOnly is not true && query.ReturnExtentOnly is not true
            && string.IsNullOrWhiteSpace(query.OutStatistics);

    private static bool HasEverySelectedRow(FeatureServerQueryParams query, HashSet<string> returnedObjectIds)
        => query.ObjectIds is { Count: > 0 } selected && returnedObjectIds.Count >= selected.Distinct().Count();

    private static bool HaveSameRows(FeatureServerQueryResponse page, FeatureServerQueryResponse other)
        => page.Features is { Count: > 0 } rows && other.Features is { } otherRows && rows.Count == otherRows.Count
            && rows.Zip(otherRows).All(pair => Serialize(pair.First).AsSpan().SequenceEqual(Serialize(pair.Second)));

    private static byte[] Serialize(FeatureServerFeature feature)
        => JsonSerializer.SerializeToUtf8Bytes(feature, FeatureServerJsonContext.Default.FeatureServerFeature);

    /// <summary>Executes an aggregate statistics query against the specified FeatureServer layer.</summary>
    public async Task<FeatureServerQueryResponse> QueryStatisticsAsync(
        string serviceId, int layerId, FeatureServerStatisticsParams query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);

        var parameters = BuildStatisticsParams(query);
        var body = await ExecuteQueryAsync(serviceId, layerId, parameters, cancellationToken).ConfigureAwait(false);
        return DeserializeQueryResponse(body);
    }

    /// <summary>Validates a SQL WHERE expression against the specified FeatureServer layer.</summary>
    public async Task<FeatureServerValidateSqlResponse> ValidateSqlAsync(
        string serviceId, int layerId, string where, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(where);

        var parameters = new List<(string Key, string? Value)>
        {
            ("where", where),
            ("f", "json"),
        };

        var basePath = $"{ServicePath(serviceId)}/{layerId}/validateSQL";
        var body = await PostQueryAsync(basePath, parameters, cancellationToken).ConfigureAwait(false);
        return GeoServicesHttp.Json.Read(body, FeatureServerJsonContext.Default.FeatureServerValidateSqlResponse, "validateSQL response");
    }

    /// <summary>Executes a raw query and returns the unbuffered HTTP response for caller-managed streaming.</summary>
    public async Task<HttpResponseMessage> QueryRawAsync(
        string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);

        return await SendRawQueryWithAcceptAsync(serviceId, layerId, query, cancellationToken).ConfigureAwait(false);
    }

    private static int GetReturnedPageCount(FeatureServerQueryResponse page, FeatureServerQueryParams query)
        => query.ReturnIdsOnly is true
            ? page.ObjectIds?.Count ?? 0
            : page.Features?.Count ?? 0;

    private static List<string>? ReadPageObjectIds(FeatureServerQueryResponse page, FeatureServerQueryParams query)
    {
        if (query.ReturnIdsOnly is true)
        {
            return page.ObjectIds?.Select(static objectId => objectId.ToString(CultureInfo.InvariantCulture)).ToList();
        }

        // A distinct GeoJSON row stands for many records, so its id identifies nothing.
        if (page.Features is null || query is { ReturnDistinctValues: true, Format: FeatureServerFormat.GeoJson })
        {
            return null;
        }

        var objectIds = page.Features
            .Select(feature => feature.Id ?? TryGetFeatureId(feature, page.ObjectIdFieldName)).OfType<string>().ToList();
        return objectIds.Count == page.Features.Count ? objectIds : null;
    }

    private static HonuaHttpException CreateRepeatedRowsFailure(FeatureServerQueryParams query)
        => GeoServicesHttp.Json.Invalid(
            $"The source re-served records already returned at resultOffset {query.ResultOffset ?? 0}; it ignores or repeats " +
            "resultOffset, so offset paging cannot complete without duplicates. " +
            (query.ReturnIdsOnly is true
                ? "Narrow the Where clause so that all object IDs fit in one answer."
                : "Use QueryAllFeaturesByObjectIdBatchesAsync for sources without reliable pagination, or set MaxPages to 1 to read only the first page."));
}
