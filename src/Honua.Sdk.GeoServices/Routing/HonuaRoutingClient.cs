// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Text.Json;
using Honua.Sdk.Abstractions.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.GeoServices.Routing;

/// <summary>GeoServices NAServer implementation of routing and network-analysis operations.</summary>
public sealed partial class HonuaRoutingClient : IHonuaRoutingClient
{
    private const string BestSequenceUnsupportedMessage =
        "The target NAServer route layer does not support best-sequence stop optimization (findBestSequence=false). " +
        "Use GetDirectionsAsync to solve stops in input order.";

    private static readonly RoutingCapabilities ProviderCapabilities = new()
    {
        SupportsDirections = true,
        SupportsRouteOptimization = true,
        SupportsServiceAreas = true,
        SupportsClosestFacility = true,
        SupportsOriginDestinationCostMatrix = true,
        SupportsTravelModes = true,
        SupportsPointBarriers = true,
        SupportsDirectionsLanguage = true,
        NativeSurface = "GeoServices NAServer"
    };

    private static readonly RoutingCapabilities ProviderCapabilitiesWithoutOptimization = ProviderCapabilities with
    {
        SupportsRouteOptimization = false,
        UnsupportedReason = BestSequenceUnsupportedMessage,
    };

    private readonly HttpClient _http;
    private readonly HonuaGeoServicesClientOptions _options;
    private readonly ConcurrentDictionary<(string ServiceId, string LayerName), bool> _bestSequenceSupport = new();

    /// <summary>Initializes a new instance of the <see cref="HonuaRoutingClient"/> class.</summary>
    [ActivatorUtilitiesConstructor]
    public HonuaRoutingClient(HttpClient httpClient, IOptions<HonuaGeoServicesClientOptions> options)
        : this(httpClient, GetOptionsValue(options))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaRoutingClient"/> class.</summary>
    public HonuaRoutingClient(HttpClient httpClient, HonuaGeoServicesClientOptions options)
    {
        _http = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc />
    public string ProviderName => "geoservices-naserver";

    /// <inheritdoc />
    public RoutingCapabilities Capabilities => IsDefaultRouteLayerOptimizationDisabled()
        ? ProviderCapabilitiesWithoutOptimization
        : ProviderCapabilities;

    /// <inheritdoc />
    public async Task<RouteServiceMetadata> GetServiceMetadataAsync(
        RouteServiceMetadataRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var serviceId = ResolveServiceId(request.ServiceId);
        var layerName = ResolveLayerName(request.RouteLayerName, _options.RoutingRouteLayerName);
        var path = BuildNasLayerPath(serviceId, layerName);
        var body = await GetStringAsync($"{path}?f=json", cancellationToken).ConfigureAwait(false);

        using var document = GeoServicesHttp.Json.ReadDocument(body, "routing response");
        var root = document.RootElement;
        RecordBestSequenceCapability(serviceId, layerName, root);
        return new RouteServiceMetadata
        {
            ServiceId = serviceId,
            RouteLayerName = layerName,
            TravelModes = ParseTravelModes(root),
            DefaultTravelMode = ParseDefaultTravelMode(root),
            SupportedDirectionsLanguages = ParseDirectionsLanguages(root),
            RawResponse = root.Clone(),
        };
    }

    /// <summary>Creates a fluent directions builder.</summary>
    public RouteDirectionsBuilder Route() => new(this);

    private bool IsDefaultRouteLayerOptimizationDisabled()
    {
        if (string.IsNullOrWhiteSpace(_options.RoutingServiceId)
            || string.IsNullOrWhiteSpace(_options.RoutingRouteLayerName))
        {
            return false;
        }

        return _bestSequenceSupport.TryGetValue(
            NormalizeLayerKey(_options.RoutingServiceId, _options.RoutingRouteLayerName),
            out var supported) && !supported;
    }

    private void RecordBestSequenceCapability(string serviceId, string layerName, JsonElement root)
    {
        // Only record explicit capability flags; NAServer metadata's `findBestSequence: false` is a default solver setting, not a capability denial.
        foreach (var propertyName in new[] { "supportsRouteOptimization", "supportsFindBestSequence" })
        {
            if (TryGetProperty(root, propertyName, out var value)
                && value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                _bestSequenceSupport[NormalizeLayerKey(serviceId, layerName)] = value.GetBoolean();
                return;
            }
        }
    }

    private static (string ServiceId, string LayerName) NormalizeLayerKey(string serviceId, string layerName)
        => (serviceId.ToUpperInvariant(), layerName.ToUpperInvariant());
}
