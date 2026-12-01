// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Routing;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;

namespace Honua.Sdk.GeoServices.Routing;

public sealed partial class HonuaRoutingClient
{
    /// <summary>Gets directions from an origin to a destination with optional waypoints.</summary>
    public Task<RouteResult> GetDirectionsAsync(
        RoutingLocation origin,
        RoutingLocation destination,
        IReadOnlyList<RoutingLocation>? waypoints = null,
        RouteSolveOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(origin);
        ArgumentNullException.ThrowIfNull(destination);

        return GetDirectionsAsync(
            new RouteDirectionsRequest
            {
                Origin = origin,
                Destination = destination,
                Waypoints = waypoints,
                Options = options ?? new RouteSolveOptions(),
            },
            cancellationToken);
    }

    /// <summary>Gets directions for a structured route directions request.</summary>
    public async Task<RouteResult> GetDirectionsAsync(RouteDirectionsRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Origin);
        ArgumentNullException.ThrowIfNull(request.Destination);

        var stops = new List<RoutingLocation> { request.Origin };
        if (request.Waypoints is { Count: > 0 })
        {
            stops.AddRange(request.Waypoints);
        }

        stops.Add(request.Destination);
        ValidateLocations(stops, minCount: 2, nameof(request));

        var options = request.Options ?? new RouteSolveOptions();
        var form = CreateRouteSolveForm(options);
        form.Add(("stops", SerializeFeatureSet(stops)));
        form.Add(("findBestSequence", "false"));
        AddPointBarriers(form, options.PointBarriers);

        var body = await PostFormAsync(
            BuildNasOperationPath(options.ServiceId, options.RouteLayerName, "solve", _options.RoutingRouteLayerName),
            form,
            cancellationToken).ConfigureAwait(false);

        return RoutingResultParser.ParseRoute(body);
    }

    /// <summary>Optimizes stop order using NAServer <c>findBestSequence=true</c> on servers that advertise best-sequence support; Honua Server currently visits stops in input order via <see cref="GetDirectionsAsync(RouteDirectionsRequest, CancellationToken)"/>.</summary>
    public Task<RouteResult> OptimizeRouteAsync(
        IReadOnlyList<RoutingLocation> stops,
        RouteOptimizationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        return OptimizeRouteAsync(
            new RouteOptimizationRequest
            {
                Stops = stops,
                Options = options ?? new RouteOptimizationOptions(),
            },
            cancellationToken);
    }

    /// <summary>Optimizes stop order using NAServer <c>findBestSequence=true</c> on servers that support stop reordering; throws <see cref="NotSupportedException"/> when the target layer explicitly advertises route optimization unsupported or rejects stop reordering.</summary>
    public async Task<RouteResult> OptimizeRouteAsync(RouteOptimizationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Stops);
        ValidateLocations(request.Stops, minCount: 2, nameof(request.Stops));

        var options = request.Options ?? new RouteOptimizationOptions();
        var serviceId = ResolveServiceId(options.ServiceId);
        var layerName = ResolveLayerName(options.RouteLayerName, _options.RoutingRouteLayerName);
        var layerKey = NormalizeLayerKey(serviceId, layerName);

        if (_bestSequenceSupport.TryGetValue(layerKey, out var supported) && !supported)
        {
            throw new NotSupportedException(BestSequenceUnsupportedMessage);
        }

        var form = CreateRouteOptimizationForm(options);
        form.Add(("stops", SerializeFeatureSet(request.Stops)));
        AddPointBarriers(form, options.PointBarriers);

        try
        {
            var body = await PostFormAsync(
                $"{BuildNasLayerPath(serviceId, layerName)}/solve",
                form,
                cancellationToken).ConfigureAwait(false);

            return RoutingResultParser.ParseRoute(body);
        }
        catch (HonuaFeatureServerException ex) when (IsBestSequenceUnsupportedError(ex))
        {
            _bestSequenceSupport[layerKey] = false;
            throw new NotSupportedException(BestSequenceUnsupportedMessage, ex);
        }
    }

    private static bool IsBestSequenceUnsupportedError(HonuaFeatureServerException exception)
    {
        if (ContainsBestSequenceKeyword(exception.Message))
        {
            return true;
        }

        if (exception.Details is { Count: > 0 })
        {
            foreach (var detail in exception.Details)
            {
                if (ContainsBestSequenceKeyword(detail))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool ContainsBestSequenceKeyword(string? text)
        => !string.IsNullOrWhiteSpace(text)
           && (text.Contains("findBestSequence", StringComparison.OrdinalIgnoreCase)
               || text.Contains("Reorder_Stops_to_Find_Optimal_Route", StringComparison.OrdinalIgnoreCase));

    private static List<(string Key, string? Value)> CreateRouteSolveForm(RouteSolveOptions options)
    {
        var form = new List<(string Key, string? Value)>
        {
            ("f", options.ResponseFormat),
            ("returnDirections", options.ReturnDirections ? "true" : "false"),
            ("returnRoutes", options.ReturnRoutes ? "true" : "false"),
            ("useTraffic", options.UseTraffic ? "true" : null),
            ("avoidTolls", options.AvoidTolls ? "true" : null),
            ("avoidHighways", options.AvoidHighways ? "true" : null),
            ("travelMode", options.TravelMode),
            ("startTime", FormatStartTime(options.StartTime)),
            ("directionsLanguage", options.DirectionsLanguage),
            ("directionsLengthUnits", options.DirectionsLengthUnits),
            ("outputLines", options.OutputLines),
        };
        AddAdditionalParameters(form, options.AdditionalParameters);
        return form;
    }

    private static List<(string Key, string? Value)> CreateRouteOptimizationForm(RouteOptimizationOptions options)
    {
        var form = new List<(string Key, string? Value)>
        {
            ("f", options.ResponseFormat),
            ("returnDirections", options.ReturnDirections ? "true" : "false"),
            ("returnRoutes", options.ReturnRoutes ? "true" : "false"),
            ("findBestSequence", "true"),
            ("preserveFirstStop", options.PreserveFirstStop ? "true" : "false"),
            ("preserveLastStop", options.PreserveLastStop ? "true" : "false"),
            ("useTraffic", options.UseTraffic ? "true" : null),
            ("avoidTolls", options.AvoidTolls ? "true" : null),
            ("avoidHighways", options.AvoidHighways ? "true" : null),
            ("travelMode", options.TravelMode),
            ("startTime", FormatStartTime(options.StartTime)),
            ("directionsLanguage", options.DirectionsLanguage),
            ("directionsLengthUnits", options.DirectionsLengthUnits),
            ("outputLines", options.OutputLines),
        };
        AddAdditionalParameters(form, options.AdditionalParameters);
        return form;
    }
}
