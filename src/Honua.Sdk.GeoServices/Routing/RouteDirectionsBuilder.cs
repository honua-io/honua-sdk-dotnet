// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Routing;

namespace Honua.Sdk.GeoServices.Routing;

/// <summary>Fluent builder for common directions requests.</summary>
public sealed class RouteDirectionsBuilder
{
    private readonly HonuaRoutingClient _client;
    private readonly List<RoutingLocation> _waypoints = [];
    private RoutingLocation? _origin;
    private RoutingLocation? _destination;
    private RouteSolveOptions _options = new();

    internal RouteDirectionsBuilder(HonuaRoutingClient client)
    {
        _client = client;
    }

    /// <summary>Sets the route origin.</summary>
    public RouteDirectionsBuilder From(RoutingLocation origin)
    {
        _origin = origin ?? throw new ArgumentNullException(nameof(origin));
        return this;
    }

    /// <summary>Sets the route destination.</summary>
    public RouteDirectionsBuilder To(RoutingLocation destination)
    {
        _destination = destination ?? throw new ArgumentNullException(nameof(destination));
        return this;
    }

    /// <summary>Adds an intermediate stop.</summary>
    public RouteDirectionsBuilder Via(RoutingLocation waypoint)
    {
        _waypoints.Add(waypoint ?? throw new ArgumentNullException(nameof(waypoint)));
        return this;
    }

    /// <summary>Requests traffic-aware routing.</summary>
    public RouteDirectionsBuilder WithTraffic()
    {
        _options = CopyOptions(useTraffic: true);
        return this;
    }

    /// <summary>Requests toll-road avoidance when supported.</summary>
    public RouteDirectionsBuilder AvoidTolls()
    {
        _options = CopyOptions(avoidTolls: true);
        return this;
    }

    /// <summary>Requests highway avoidance when supported.</summary>
    public RouteDirectionsBuilder AvoidHighways()
    {
        _options = CopyOptions(avoidHighways: true);
        return this;
    }

    /// <summary>Sets the provider travel mode.</summary>
    public RouteDirectionsBuilder WithTravelMode(string travelMode)
    {
        if (string.IsNullOrWhiteSpace(travelMode))
        {
            throw new ArgumentException("Travel mode cannot be empty.", nameof(travelMode));
        }

        _options = CopyOptions(travelMode: travelMode);
        return this;
    }

    /// <summary>Replaces the route solve options.</summary>
    public RouteDirectionsBuilder WithOptions(RouteSolveOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        return this;
    }

    /// <summary>Executes the built route solve request.</summary>
    public Task<RouteResult> ExecuteAsync(CancellationToken cancellationToken = default)
    {
        if (_origin is null)
        {
            throw new InvalidOperationException("Route origin has not been set.");
        }

        if (_destination is null)
        {
            throw new InvalidOperationException("Route destination has not been set.");
        }

        return _client.GetDirectionsAsync(_origin, _destination, _waypoints, _options, cancellationToken);
    }

    private RouteSolveOptions CopyOptions(
        bool? useTraffic = null,
        bool? avoidTolls = null,
        bool? avoidHighways = null,
        string? travelMode = null)
        => new()
        {
            ServiceId = _options.ServiceId,
            RouteLayerName = _options.RouteLayerName,
            ResponseFormat = _options.ResponseFormat,
            ReturnDirections = _options.ReturnDirections,
            ReturnRoutes = _options.ReturnRoutes,
            UseTraffic = useTraffic ?? _options.UseTraffic,
            AvoidTolls = avoidTolls ?? _options.AvoidTolls,
            AvoidHighways = avoidHighways ?? _options.AvoidHighways,
            TravelMode = travelMode ?? _options.TravelMode,
            StartTime = _options.StartTime,
            DirectionsLanguage = _options.DirectionsLanguage,
            DirectionsLengthUnits = _options.DirectionsLengthUnits,
            OutputLines = _options.OutputLines,
            PointBarriers = _options.PointBarriers,
            AdditionalParameters = _options.AdditionalParameters,
        };
}
