// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions.Routing;

namespace Honua.Sdk.GeoServices.Routing;

public sealed partial class HonuaRoutingClient
{
    /// <summary>Finds the closest facilities for one or more incident locations.</summary>
    public Task<ClosestFacilityResult> FindClosestFacilityAsync(
        IReadOnlyList<RoutingLocation> incidents,
        IReadOnlyList<RoutingLocation> facilities,
        ClosestFacilityOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        return FindClosestFacilityAsync(
            new ClosestFacilityRequest
            {
                Incidents = incidents,
                Facilities = facilities,
                Options = options ?? new ClosestFacilityOptions(),
            },
            cancellationToken);
    }

    /// <summary>Finds the closest facilities for one or more incident locations using a structured request.</summary>
    public async Task<ClosestFacilityResult> FindClosestFacilityAsync(ClosestFacilityRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Incidents);
        ArgumentNullException.ThrowIfNull(request.Facilities);

        ValidateLocations(request.Incidents, minCount: 1, nameof(request.Incidents));
        ValidateLocations(request.Facilities, minCount: 1, nameof(request.Facilities));

        var options = request.Options ?? new ClosestFacilityOptions();
        var form = new List<(string Key, string? Value)>
        {
            ("f", options.ResponseFormat),
            ("incidents", SerializeFeatureSet(request.Incidents)),
            ("facilities", SerializeFeatureSet(request.Facilities)),
            ("defaultTargetFacilityCount", options.TargetFacilityCount?.ToString(CultureInfo.InvariantCulture)),
            ("travelDirection", options.TravelDirection),
            ("returnDirections", options.ReturnDirections ? "true" : "false"),
            ("returnRoutes", options.ReturnRoutes ? "true" : "false"),
            ("travelMode", options.TravelMode),
            ("startTime", FormatStartTime(options.StartTime)),
            ("directionsLanguage", options.DirectionsLanguage),
        };
        AddPointBarriers(form, options.PointBarriers);
        AddAdditionalParameters(form, options.AdditionalParameters);

        var body = await PostFormAsync(
            BuildNasOperationPath(
                options.ServiceId,
                options.ClosestFacilityLayerName,
                "solveClosestFacility",
                _options.RoutingClosestFacilityLayerName),
            form,
            cancellationToken).ConfigureAwait(false);

        return RoutingResultParser.ParseClosestFacility(body);
    }
}
