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
        _options = CopyOptions(new RouteOptionsPatch { UseTraffic = true });
        return this;
    }

    /// <summary>Requests toll-road avoidance when supported.</summary>
    public RouteDirectionsBuilder AvoidTolls()
    {
        _options = CopyOptions(new RouteOptionsPatch { AvoidTolls = true });
        return this;
    }

    /// <summary>Requests highway avoidance when supported.</summary>
    public RouteDirectionsBuilder AvoidHighways()
    {
        _options = CopyOptions(new RouteOptionsPatch { AvoidHighways = true });
        return this;
    }

    /// <summary>Sets the provider travel mode.</summary>
    public RouteDirectionsBuilder WithTravelMode(string travelMode)
    {
        if (string.IsNullOrWhiteSpace(travelMode))
        {
            throw new ArgumentException("Travel mode cannot be empty.", nameof(travelMode));
        }

        _options = CopyOptions(new RouteOptionsPatch { TravelMode = travelMode });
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

    private RouteSolveOptions CopyOptions(RouteOptionsPatch patch)
        => new()
        {
            ServiceId = _options.ServiceId,
            RouteLayerName = _options.RouteLayerName,
            ResponseFormat = _options.ResponseFormat,
            ReturnDirections = _options.ReturnDirections,
            ReturnRoutes = _options.ReturnRoutes,
            UseTraffic = patch.UseTraffic ?? _options.UseTraffic,
            AvoidTolls = patch.AvoidTolls ?? _options.AvoidTolls,
            AvoidHighways = patch.AvoidHighways ?? _options.AvoidHighways,
            TravelMode = patch.TravelMode ?? _options.TravelMode,
            StartTime = _options.StartTime,
            DirectionsLanguage = _options.DirectionsLanguage,
            DirectionsLengthUnits = _options.DirectionsLengthUnits,
            OutputLines = _options.OutputLines,
            PointBarriers = _options.PointBarriers,
            AdditionalParameters = _options.AdditionalParameters,
        };

    private readonly record struct RouteOptionsPatch
    {
        public bool? UseTraffic { get; init; }
        public bool? AvoidTolls { get; init; }
        public bool? AvoidHighways { get; init; }
        public string? TravelMode { get; init; }
    }
}
