// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.Models;

namespace Honua.Sdk.OgcFeatures;

/// <summary>
/// Client interface for the Honua OGC API Features read/query API.
/// </summary>
public interface IHonuaOgcFeaturesClient
{
    /// <summary>
    /// Gets the OGC API landing page with service metadata and navigation links.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The landing page response.</returns>
    Task<OgcLandingPage> GetLandingPageAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the conformance declaration listing supported OGC standards.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The conformance response with URIs of supported conformance classes.</returns>
    Task<OgcConformance> GetConformanceAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists all available feature collections.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A list of collections with metadata.</returns>
    Task<IReadOnlyList<OgcCollection>> ListCollectionsAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets metadata for a specific collection.
    /// </summary>
    /// <param name="collectionId">The collection identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Collection metadata including extent, CRS, and links.</returns>
    Task<OgcCollection> GetCollectionAsync(string collectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the queryable properties for a collection (JSON Schema).
    /// </summary>
    /// <param name="collectionId">The collection identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Queryable properties as a JSON Schema object.</returns>
    Task<OgcQueryables> GetQueryablesAsync(string collectionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a single page of features from a collection.
    /// </summary>
    /// <param name="collectionId">The collection identifier.</param>
    /// <param name="query">Optional query parameters for filtering, paging, and projection.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A GeoJSON FeatureCollection with features and paging links.</returns>
    Task<OgcFeatureCollection> GetItemsAsync(string collectionId, OgcItemsParams? query = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a single feature by ID from a collection.
    /// </summary>
    /// <param name="collectionId">The collection identifier.</param>
    /// <param name="featureId">The feature identifier.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The requested GeoJSON feature.</returns>
    Task<OgcFeature> GetItemAsync(string collectionId, string featureId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets features from a collection with automatic paging via <see cref="IAsyncEnumerable{T}"/>.
    /// Follows HATEOAS "next" links for subsequent pages.
    /// </summary>
    /// <param name="collectionId">The collection identifier.</param>
    /// <param name="query">Optional query parameters for filtering and projection.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>An async enumerable of feature collection pages.</returns>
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
