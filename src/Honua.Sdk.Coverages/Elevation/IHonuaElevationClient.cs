// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Coverages.Elevation;

/// <summary>AOT-safe client contract for Honua point and profile elevation endpoints.</summary>
public interface IHonuaElevationClient
{
    /// <summary>Samples elevation at a single coordinate (<c>GET /elevation/{datasetId}/value</c>).</summary>
    Task<ElevationValueResponse> GetValueAsync(string datasetId, ElevationValueRequest request, CancellationToken cancellationToken = default);

    /// <summary>Samples elevation along a WKT LineString (<c>GET /elevation/{datasetId}/profile</c>).</summary>
    Task<ElevationProfileResponse> GetProfileAsync(string datasetId, ElevationProfileRequest request, CancellationToken cancellationToken = default);
}
