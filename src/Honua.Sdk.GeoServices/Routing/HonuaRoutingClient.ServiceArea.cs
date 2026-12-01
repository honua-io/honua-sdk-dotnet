// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions.Routing;

namespace Honua.Sdk.GeoServices.Routing;

public sealed partial class HonuaRoutingClient
{
    /// <summary>Gets the service area reachable from <paramref name="center"/> within <paramref name="travelTime"/>.</summary>
    public Task<ServiceAreaResult> GetServiceAreaAsync(
        RoutingLocation center,
        TimeSpan travelTime,
        ServiceAreaOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(center);

        return GetServiceAreaAsync(
            new ServiceAreaRequest
            {
                Center = center,
                TravelTime = travelTime,
                Options = options ?? new ServiceAreaOptions(),
            },
            cancellationToken);
    }

    /// <summary>Gets a service area polygon for a structured service-area request.</summary>
    public async Task<ServiceAreaResult> GetServiceAreaAsync(ServiceAreaRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Center);

        if (request.TravelTime <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Travel time must be greater than zero.");
        }

        ValidateLocations([request.Center], minCount: 1, nameof(request));

        var options = request.Options ?? new ServiceAreaOptions();
        var form = new List<(string Key, string? Value)>
        {
            ("f", options.ResponseFormat),
            ("facilities", SerializeFeatureSet([request.Center])),
            ("defaultBreaks", request.TravelTime.TotalMinutes.ToString("0.###", CultureInfo.InvariantCulture)),
            ("travelDirection", options.TravelDirection),
            ("outputPolygons", options.OutputPolygons),
            ("mergeSimilarPolygonRanges", options.MergeSimilarPolygonRanges ? "true" : "false"),
            ("travelMode", options.TravelMode),
            ("startTime", FormatStartTime(options.StartTime)),
        };
        AddPointBarriers(form, options.PointBarriers);
        AddAdditionalParameters(form, options.AdditionalParameters);

        var body = await PostFormAsync(
            BuildNasOperationPath(
                options.ServiceId,
                options.ServiceAreaLayerName,
                "solveServiceArea",
                _options.RoutingServiceAreaLayerName),
            form,
            cancellationToken).ConfigureAwait(false);

        return RoutingResultParser.ParseServiceArea(body);
    }
}
