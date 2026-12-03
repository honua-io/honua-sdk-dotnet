// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Routing;

/// <summary>
/// Provider-neutral routing and network-analysis client contract.
/// </summary>
public interface IHonuaRoutingClient
{
    /// <summary>Stable provider name for diagnostics and adapter selection.</summary>
    string ProviderName { get; }

    /// <summary>Provider capabilities for routing operations.</summary>
    RoutingCapabilities Capabilities { get; }

    /// <summary>
    /// Gets routing service metadata such as travel modes and supported directions languages.
    /// </summary>
    Task<RouteServiceMetadata> GetServiceMetadataAsync(RouteServiceMetadataRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets directions from an origin to a destination with optional waypoints.
    /// </summary>
    Task<RouteResult> GetDirectionsAsync(RouteDirectionsRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Optimizes the order of route stops using provider best-sequence routing.
    /// </summary>
    Task<RouteResult> OptimizeRouteAsync(RouteOptimizationRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a service area / isochrone polygon around a center location.
    /// </summary>
    Task<ServiceAreaResult> GetServiceAreaAsync(ServiceAreaRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the closest facilities for one or more incident locations.
    /// </summary>
    Task<ClosestFacilityResult> FindClosestFacilityAsync(ClosestFacilityRequest request, CancellationToken cancellationToken = default);

    /// <summary>Solves an origin-destination cost matrix across origins and destinations.</summary>
    Task<OriginDestinationCostMatrixResult> SolveOriginDestinationCostMatrixAsync(
        OriginDestinationCostMatrixRequest request,
        CancellationToken cancellationToken = default)
        => throw new NotSupportedException("This implementation does not support origin-destination cost matrix solving.");
}
