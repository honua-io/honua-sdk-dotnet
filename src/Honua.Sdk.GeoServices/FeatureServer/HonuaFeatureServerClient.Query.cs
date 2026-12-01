// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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

        var body = await ExecuteQueryAsync(serviceId, layerId, BuildQueryParams(query), cancellationToken).ConfigureAwait(false);
        return DeserializeQueryResponse(body);
    }

    /// <summary>Gets a single feature by object ID from the specified FeatureServer layer.</summary>
    public async Task<FeatureServerFeature?> GetFeatureAsync(
        string serviceId,
        int layerId,
        long objectId,
        FeatureServerQueryParams? query = null,
        CancellationToken cancellationToken = default)
    {
        var response = await QueryAsync(
            serviceId,
            layerId,
            (query ?? new FeatureServerQueryParams()) with
            {
                ObjectIds = [objectId],
                ResultRecordCount = 1
            },
            cancellationToken).ConfigureAwait(false);

        return response.Features is { Count: > 0 } features ? features[0] : null;
    }

    /// <summary>Queries the total matching feature count for the specified FeatureServer layer.</summary>
    public async Task<long> QueryCountAsync(
        string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);

        var parameters = BuildQueryParams(query);
        parameters.Add(("returnCountOnly", "true"));

        var body = await ExecuteQueryAsync(serviceId, layerId, parameters, cancellationToken).ConfigureAwait(false);
        var response = DeserializeQueryResponse(body);
        return response.Count
            ?? throw new HonuaFeatureServerException(HttpStatusCode.OK, "FeatureServer count response did not contain a count.");
    }

    /// <summary>Queries only matching object IDs for the specified FeatureServer layer.</summary>
    public async Task<IReadOnlyList<long>> QueryIdsAsync(
        string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);

        var parameters = BuildQueryParams(query);
        parameters.Add(("returnIdsOnly", "true"));

        var body = await ExecuteQueryAsync(serviceId, layerId, parameters, cancellationToken).ConfigureAwait(false);
        var response = DeserializeQueryResponse(body);
        return response.ObjectIds ?? [];
    }

    /// <summary>Queries the bounding extent of matching features for the specified FeatureServer layer.</summary>
    public async Task<FeatureServerExtent> QueryExtentAsync(
        string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);

        var parameters = BuildQueryParams(query);
        parameters.Add(("returnExtentOnly", "true"));

        var body = await ExecuteQueryAsync(serviceId, layerId, parameters, cancellationToken).ConfigureAwait(false);
        var response = DeserializeQueryResponse(body);
        return response.Extent
            ?? throw new HonuaFeatureServerException(HttpStatusCode.OK, "Server did not return extent.", body);
    }

    /// <summary>Streams query pages automatically using result offset pagination until exhausted.</summary>
    public async IAsyncEnumerable<FeatureServerQueryResponse> QueryPagesAsync(
        string serviceId, int layerId, FeatureServerQueryParams query,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);

        var currentQuery = query;
        var pageCount = 0;
        var tracker = new PageProgressTracker();
        while (pageCount < MaxAutoPages)
        {
            var page = await QueryAsync(serviceId, layerId, currentQuery, cancellationToken).ConfigureAwait(false);
            tracker.RecordOrThrow(page, currentQuery);
            yield return page;

            var returnedCount = GetReturnedPageCount(page, currentQuery);
            if (!page.ExceededTransferLimit || returnedCount == 0)
            {
                yield break;
            }

            var currentOffset = currentQuery.ResultOffset ?? 0;
            currentQuery = currentQuery with { ResultOffset = currentOffset + returnedCount };
            pageCount++;
        }

        throw new InvalidOperationException(
            $"Auto-pagination safety limit reached ({MaxAutoPages} pages). " +
            "Use manual paging with QueryAsync for larger result sets.");
    }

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
        var body = await PostFormAsync(basePath, parameters, cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize(body, FeatureServerJsonContext.Default.FeatureServerValidateSqlResponse)
            ?? throw new HonuaFeatureServerException(HttpStatusCode.OK, "Failed to deserialize validateSQL response.", body);
    }

    /// <summary>Executes a query and decodes the response as a unified vector payload feature set.</summary>
    public async Task<VectorPayloadFeatureSet> QueryVectorAsync(
        string serviceId,
        int layerId,
        FeatureServerQueryParams query,
        VectorPayloadFormat? format = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);

        var vectorFormat = format ?? FeatureServerVectorFormats.FromFeatureServerFormat(query.Format);
        var protocolFormat = FeatureServerVectorFormats.ToFeatureServerFormat(vectorFormat);

        using var response = await SendQueryAsync(
            serviceId,
            layerId,
            BuildQueryParams(query with { Format = protocolFormat }),
            cancellationToken).ConfigureAwait(false);

        if (ShouldBufferVectorJson(response, vectorFormat))
        {
            var body = await GeoServicesHttp.ReadStringWithLimitAsync(response, _maxResponseBytes, cancellationToken).ConfigureAwait(false);
            GeoServicesHttp.EnsureSuccess(response, body);
            using var jsonStream = new MemoryStream(Encoding.UTF8.GetBytes(body));
            return await VectorPayloadReaders.ReadAsync(jsonStream, vectorFormat, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return await VectorPayloadReaders.ReadAsync(stream, vectorFormat, cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Executes a raw query and returns the unbuffered HTTP response for caller-managed streaming.</summary>
    public async Task<HttpResponseMessage> QueryRawAsync(
        string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);

        return await SendRawQueryWithAcceptAsync(serviceId, layerId, query, cancellationToken).ConfigureAwait(false);
    }

    private static bool ShouldBufferVectorJson(HttpResponseMessage response, VectorPayloadFormat vectorFormat)
    {
        var mediaType = response.Content.Headers.ContentType?.MediaType;
        return !response.IsSuccessStatusCode
            || vectorFormat is VectorPayloadFormat.GeoServicesJson or VectorPayloadFormat.GeoJson
            || IsJsonMediaType(mediaType);
    }

    private static int GetReturnedPageCount(FeatureServerQueryResponse page, FeatureServerQueryParams query)
        => query.ReturnIdsOnly is true
            ? page.ObjectIds?.Count ?? 0
            : page.Features?.Count ?? 0;

    private static IReadOnlyList<long>? ReadPageObjectIds(FeatureServerQueryResponse page, FeatureServerQueryParams query)
    {
        if (query.ReturnIdsOnly is true)
        {
            return page.ObjectIds;
        }

        if (string.IsNullOrEmpty(page.ObjectIdFieldName) || page.Features is null)
        {
            return null;
        }

        var objectIds = new List<long>(page.Features.Count);
        foreach (var feature in page.Features)
        {
            if (feature.Attributes is null
                || !feature.Attributes.TryGetValue(page.ObjectIdFieldName, out var value)
                || !value.TryGetInt64(out var objectId))
            {
                return null;
            }

            objectIds.Add(objectId);
        }

        return objectIds;
    }

    private static byte[] FingerprintPage(FeatureServerQueryResponse page)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var objectId in page.ObjectIds ?? [])
        {
            hash.AppendData(Encoding.UTF8.GetBytes(objectId.ToString(CultureInfo.InvariantCulture) + ","));
        }

        foreach (var feature in page.Features ?? [])
        {
            AppendFeatureToHash(hash, feature);
        }

        return hash.GetHashAndReset();
    }

    private static void AppendFeatureToHash(IncrementalHash hash, FeatureServerFeature feature)
    {
        foreach (var (name, value) in feature.Attributes ?? [])
        {
            hash.AppendData(Encoding.UTF8.GetBytes(name));
            hash.AppendData(Encoding.UTF8.GetBytes(value.GetRawText()));
        }

        hash.AppendData(Encoding.UTF8.GetBytes(feature.Geometry?.GetRawText() ?? "null"));
        hash.AppendData("\n"u8);
    }

    private static InvalidOperationException CreateRepeatedPageException(FeatureServerQueryParams query) =>
        new(
            $"The source re-served records already returned at resultOffset {query.ResultOffset ?? 0}; it ignores or repeats " +
            "resultOffset, so offset paging cannot complete without duplicates. " +
            "Use QueryAllFeaturesByObjectIdBatchesAsync for sources without reliable pagination.");

    private sealed class PageProgressTracker
    {
        private HashSet<long>? _yieldedObjectIds;
        private byte[]? _previousPageFingerprint;

        internal void RecordOrThrow(FeatureServerQueryResponse page, FeatureServerQueryParams query)
        {
            var pageObjectIds = ReadPageObjectIds(page, query);
            if (pageObjectIds is not null)
            {
                RecordObjectIdsOrThrow(pageObjectIds, query);
                return;
            }

            var fingerprint = FingerprintPage(page);
            if (_previousPageFingerprint is not null && fingerprint.AsSpan().SequenceEqual(_previousPageFingerprint))
            {
                throw CreateRepeatedPageException(query);
            }

            _previousPageFingerprint = fingerprint;
        }

        private void RecordObjectIdsOrThrow(IReadOnlyList<long> pageObjectIds, FeatureServerQueryParams query)
        {
            _yieldedObjectIds ??= [];
            if (pageObjectIds.Any(objectId => !_yieldedObjectIds.Add(objectId)))
            {
                throw CreateRepeatedPageException(query);
            }
        }
    }
}
