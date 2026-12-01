// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.GeoServices.StaticMap;

/// <summary>Typed client interface for Honua StaticMap image rendering endpoints.</summary>
public interface IHonuaStaticMapClient
{
    /// <summary>Builds the validated StaticMap request URI for a center+zoom or bounding-box request.</summary>
    Uri BuildUrl(StaticMapRequest request);

    /// <summary>Fetches a bounded static map image from <c>GET /static/{serviceId}/...</c>; dispose the returned result when done.</summary>
    Task<StaticMapImageResult> GetMapAsync(
        StaticMapRequest request,
        CancellationToken cancellationToken = default);
}
