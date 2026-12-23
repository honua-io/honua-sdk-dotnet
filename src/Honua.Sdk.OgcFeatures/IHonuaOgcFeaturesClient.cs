// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Http;
using Honua.Sdk.OgcFeatures.Models;

namespace Honua.Sdk.OgcFeatures;

/// <summary>
/// Client interface for the Honua OGC API Features read/query API.
/// </summary>
public interface IHonuaOgcFeaturesClient
{
    /// <summary>Largest page of vector features that is read into memory, in bytes. The default is 64 MiB.</summary>
    long MaxResponseBytes => BoundedHttpContentReader.DefaultMaxResponseBytes;

    /// <summary>
    /// Gets the OGC API landing page with service metadata and navigation links.
    /// </summary>
    Task<OgcLandingPage> GetLandingPageAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the conformance declaration listing supported OGC standards.
    /// </summary>
    Task<OgcConformance> GetConformanceAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists all available feature collections.
    /// </summary>
    Task<IReadOnlyList<OgcCollection>> ListCollectionsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets metadata for a specific collection.
    /// </summary>
    Task<OgcCollection> GetCollectionAsync(string collectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the queryable properties for a collection (JSON Schema).
    /// </summary>
    Task<OgcQueryables> GetQueryablesAsync(string collectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a single page of features from a collection.
    /// </summary>
    Task<OgcFeatureCollection> GetItemsAsync(string collectionId, OgcItemsParams? query = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a single feature by ID from a collection.
    /// </summary>
    Task<OgcFeature> GetItemAsync(string collectionId, string featureId, CancellationToken cancellationToken = default);

    /// <summary>Streams every page of a collection by following next links, or throws <see cref="InvalidOperationException"/> when a link repeats or a page is empty before the end.</summary>
    IAsyncEnumerable<OgcFeatureCollection> GetItemsPagesAsync(string collectionId, OgcItemsParams? query = null, CancellationToken cancellationToken = default);

    /// <summary>Gets features in a raw HTTP response for non-JSON formats (GML, CSV, HTML, Parquet, Arrow); the caller owns response disposal.</summary>
    Task<HttpResponseMessage> GetItemsRawAsync(string collectionId, OgcItemsParams? query = null, CancellationToken cancellationToken = default);

    /// <summary>Gets features as a status- and content-type-validated raw stream for the requested format (such as Parquet or Arrow); decoding is left to the caller and the returned stream owns response disposal.</summary>
    Task<Stream> GetItemsStreamAsync(
        string collectionId,
        OgcFeaturesFormat format,
        CancellationToken cancellationToken = default)
    {
        return GetItemsStreamAsync(collectionId, new OgcItemsParams { Format = format }, cancellationToken);
    }

    /// <summary>Gets features as a status- and content-type-validated raw stream using query parameters (including columnar formats such as Parquet or Arrow); decoding is left to the caller and the returned stream owns response disposal.</summary>
    async Task<Stream> GetItemsStreamAsync(
        string collectionId,
        OgcItemsParams? query = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(collectionId);
        var response = await GetItemsRawAsync(collectionId, query, cancellationToken).ConfigureAwait(false);
        return await HonuaOgcFeaturesClient.OpenValidatedStreamAsync(response, query?.Format, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Aggregates collection features into H3 hexagonal grid cells at the given resolution.</summary>
    Task<OgcFeatureCollection> QueryH3Async(
        string collectionId,
        int resolution,
        CancellationToken cancellationToken = default)
        => QueryH3Async(collectionId, new OgcH3Params { Resolution = resolution }, cancellationToken);

    /// <summary>Aggregates collection features into H3 hexagonal grid cells using typed H3 query parameters.</summary>
    Task<OgcFeatureCollection> QueryH3Async(
        string collectionId,
        OgcH3Params query,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This implementation does not support OGC API Features H3 aggregation.");
}
