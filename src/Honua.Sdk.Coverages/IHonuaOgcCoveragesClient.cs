// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Coverages.Models;

namespace Honua.Sdk.Coverages;

/// <summary>Client interface for the Honua OGC API - Coverages surface.</summary>
public interface IHonuaOgcCoveragesClient
{
    /// <summary>Gets the OGC API Coverages landing page.</summary>
    Task<OgcCoveragesLandingPage> GetLandingPageAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets the OGC API Coverages conformance declaration.</summary>
    Task<OgcCoveragesConformance> GetConformanceAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists accessible raster coverage collections.</summary>
    Task<IReadOnlyList<OgcCoverageCollection>> ListCollectionsAsync(CancellationToken cancellationToken = default);

    /// <summary>Gets metadata for a single coverage collection.</summary>
    Task<OgcCoverageCollection> GetCollectionAsync(
        string collectionId,
        CancellationToken cancellationToken = default);

    /// <summary>Gets the field-selection JSON Schema for a coverage collection.</summary>
    Task<OgcCoverageSchema> GetSchemaAsync(
        string collectionId,
        CancellationToken cancellationToken = default);

    /// <summary>Retrieves streaming raster coverage data with optional subsetting, scaling, and format parameters.</summary>
    Task<OgcCoverageResponse> GetCoverageAsync(
        string collectionId,
        OgcCoverageRequest? request = null,
        CancellationToken cancellationToken = default);
}
