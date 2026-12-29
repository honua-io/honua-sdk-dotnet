// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.Edr.Models;

namespace Honua.Sdk.OgcFeatures.Edr;

/// <summary>AOT-safe client contract for OGC API - Environmental Data Retrieval (EDR) endpoints.</summary>
public interface IHonuaEdrClient
{
    /// <summary>Retrieves the OGC API - EDR landing page.</summary>
    Task<EdrLandingPage> GetLandingPageAsync(CancellationToken cancellationToken = default);

    /// <summary>Retrieves the OGC API - EDR conformance declaration.</summary>
    Task<EdrConformance> GetConformanceAsync(CancellationToken cancellationToken = default);

    /// <summary>Lists all OGC API - EDR collections.</summary>
    Task<EdrCollections> GetCollectionsAsync(CancellationToken cancellationToken = default);

    /// <summary>Retrieves metadata for a single OGC API - EDR collection.</summary>
    Task<EdrCollection> GetCollectionAsync(string collectionId, CancellationToken cancellationToken = default);

    /// <summary>Runs a point time-series position query returning CoverageJSON, or <c>null</c> on HTTP 204.</summary>
    Task<EdrCoverageResponse?> QueryPositionAsync(string collectionId, EdrPositionRequest request, CancellationToken cancellationToken = default);

    /// <summary>Runs an area/subset cube query returning CoverageJSON, or <c>null</c> on HTTP 204.</summary>
    Task<EdrCoverageResponse?> QueryCubeAsync(string collectionId, EdrCubeRequest request, CancellationToken cancellationToken = default);
}
