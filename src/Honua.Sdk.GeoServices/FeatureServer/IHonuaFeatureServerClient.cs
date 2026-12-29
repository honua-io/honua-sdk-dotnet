// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Runtime.CompilerServices;
using Honua.Sdk.GeoServices.FeatureServer.Models;
namespace Honua.Sdk.GeoServices.FeatureServer;

/// <summary>
/// Client interface for the Honua FeatureServer (GeoServices) read/query API.
/// </summary>
public interface IHonuaFeatureServerClient
{
    /// <summary>Largest page of vector features that is read into memory, in bytes. The default is 64 MiB.</summary>
    long MaxResponseBytes => HonuaFeatureServerClientOptions.DefaultMaxResponseBytes;

    /// <summary>Lists folders and services published under the GeoServices REST services directory.</summary>
    Task<FeatureServerServiceDirectory> ListServicesAsync(string? folder = null, CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This implementation does not support GeoServices directory listing.");

    /// <summary>Walks the GeoServices REST services directory and returns every discovered layer matching this client's service type.</summary>
    Task<IReadOnlyList<FeatureServerDiscoveredLayer>> ListLayersAsync(CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This implementation does not support GeoServices layer discovery.");

    /// <summary>
    /// Gets service-level metadata for a FeatureServer service.
    /// </summary>
    Task<FeatureServerServiceInfo> GetServiceInfoAsync(string serviceId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets detailed metadata for a specific layer in a FeatureServer service.
    /// </summary>
    Task<FeatureServerLayerInfo> GetLayerInfoAsync(string serviceId, int layerId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a feature query and returns a single page of results.
    /// </summary>
    Task<FeatureServerQueryResponse> QueryAsync(string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a single feature by object ID.
    /// </summary>
    Task<FeatureServerFeature?> GetFeatureAsync(
        string serviceId,
        int layerId,
        long objectId,
        FeatureServerQueryParams? query = null,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This implementation does not support FeatureServer read-by-id.");

    /// <summary>
    /// Lists attachment metadata for a batch of features with one layer <c>queryAttachments</c> request,
    /// instead of one <c>/{objectId}/attachments</c> request per feature.
    /// </summary>
    Task<FeatureServerAttachmentGroupsResponse> QueryAttachmentsAsync(
        string serviceId,
        int layerId,
        IReadOnlyList<long> objectIds,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This implementation does not support FeatureServer queryAttachments.");

    /// <summary>
    /// Executes a count-only query, returning the number of matching features.
    /// </summary>
    /// <exception cref="Honua.Sdk.GeoServices.FeatureServer.Exceptions.HonuaFeatureServerException">
    /// The response omits the count or returns a null count.
    /// </exception>
    Task<long> QueryCountAsync(string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes an IDs-only query, returning object IDs of matching features.
    /// </summary>
    Task<IReadOnlyList<long>> QueryIdsAsync(string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes an extent-only query, returning the bounding extent of matching features.
    /// </summary>
    Task<FeatureServerExtent> QueryExtentAsync(string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default);

    /// <summary>Streams every query page, or throws <see cref="InvalidOperationException"/> when a source repeats records or returns an empty page before the end.</summary>
    IAsyncEnumerable<FeatureServerQueryResponse> QueryPagesAsync(string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a statistics query on a layer.
    /// </summary>
    Task<FeatureServerQueryResponse> QueryStatisticsAsync(string serviceId, int layerId, FeatureServerStatisticsParams query, CancellationToken cancellationToken = default);

    /// <summary>Aggregates layer features into H3 hexagonal grid cells with optional filtering, k-ring expansion, and statistics.</summary>
    Task<FeatureServerQueryResponse> QueryH3Async(
        string serviceId,
        int layerId,
        FeatureServerH3Params query,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This implementation does not support FeatureServer queryH3.");

    /// <summary>
    /// Validates a SQL WHERE clause against a layer.
    /// </summary>
    Task<FeatureServerValidateSqlResponse> ValidateSqlAsync(string serviceId, int layerId, string where, CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes a query and returns the raw <see cref="HttpResponseMessage"/> for binary formats
    /// (PBF, FlatGeobuf, Parquet, etc.). The caller is responsible for disposing the response.
    /// </summary>
    Task<HttpResponseMessage> QueryRawAsync(string serviceId, int layerId, FeatureServerQueryParams query, CancellationToken cancellationToken = default);

    /// <summary>Executes a query and returns a validated raw stream for columnar formats such as Arrow or Parquet; the returned stream owns response disposal.</summary>
    async Task<Stream> QueryStreamAsync(
        string serviceId,
        int layerId,
        FeatureServerQueryParams query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);
        var response = await QueryRawAsync(serviceId, layerId, query, cancellationToken).ConfigureAwait(false);
        return await HonuaFeatureServerClient.OpenValidatedStreamAsync(response, query.Format, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Retrieves every matching feature once by object-ID batches instead of <c>resultOffset</c> paging. A batch above the source's row limit is read again in smaller batches.</summary>
    async IAsyncEnumerable<FeatureServerQueryResponse> QueryAllFeaturesByObjectIdBatchesAsync(
        string serviceId,
        int layerId,
        FeatureServerQueryParams query,
        int batchSize = 1000,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(batchSize, 0);

        var objectIds = await QueryIdsAsync(serviceId, layerId, query, cancellationToken).ConfigureAwait(false);
        var offset = 0;
        while (offset < objectIds.Count)
        {
            var batch = objectIds.Skip(offset).Take(batchSize).ToArray();
            var batchQuery = query with
            {
                ObjectIds = batch,
                ResultOffset = null,
                ResultRecordCount = null,
                ReturnIdsOnly = null,
                ReturnCountOnly = null,
                ReturnExtentOnly = null
            };
            var page = await QueryAsync(serviceId, layerId, batchQuery, cancellationToken).ConfigureAwait(false);
            var rowCount = page.Features?.Count ?? 0;
            if (page.ExceededTransferLimit && rowCount < batch.Length)
            {
                batchSize = rowCount > 0 ? rowCount : throw GeoServicesHttp.Json.Invalid(
                    $"The source returned none of the {batch.Length} features that were requested by object ID and reports that more exist.");
                continue;
            }

            offset += batch.Length;
            yield return page;
        }
    }
}
