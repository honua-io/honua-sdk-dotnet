// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.Wfs.Formats;
using Honua.Sdk.OgcFeatures.Wfs.Models;

namespace Honua.Sdk.OgcFeatures.Wfs;

/// <summary>
/// Client for WFS 2.0 read and query operations.
/// </summary>
public interface IHonuaWfsClient
{
    /// <summary>
    /// Retrieves the service capabilities document.
    /// </summary>
    Task<WfsCapabilities> GetCapabilitiesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves the schema definition for a feature type.
    /// </summary>
    Task<WfsFeatureTypeSchema> DescribeFeatureTypeAsync(string typeName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves features using the default GeoJSON output format.
    /// </summary>
    Task<WfsFeatureCollection> GetFeaturesAsync(GetFeaturesRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Retrieves features using a custom output format handler.
    /// </summary>
    /// <typeparam name="TResult">The result type produced by the handler.</typeparam>
    Task<TResult> GetFeaturesAsync<TResult>(
        GetFeaturesRequest request,
        IWfsOutputFormatHandler<TResult> handler,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the count of features matching the query (RESULTTYPE=hits).
    /// Returns <c>null</c> if the server reports "unknown".
    /// </summary>
    Task<long?> GetFeatureCountAsync(string typeName, string? filter = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Auto-pages through all matching features, yielding each feature as it becomes available.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the internal safety limit of 100 pages is
    /// reached. Use manual paging with <see cref="GetFeaturesAsync(GetFeaturesRequest, CancellationToken)"/>
    /// for result sets exceeding this limit.</exception>
    IAsyncEnumerable<WfsFeature> GetFeaturesAsyncEnumerable(
        GetFeaturesRequest request,
        CancellationToken cancellationToken = default);
}
