// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.GeoServices;

/// <summary>
/// Configuration options shared by the FeatureServer and OGC Features clients.
/// </summary>
public sealed class HonuaGeoServicesClientOptions : Honua.Sdk.Abstractions.HonuaAuthenticatedClientOptionsBase
{
    /// <summary>
    /// Default GeoServices NAServer service id used by routing clients.
    /// </summary>
    public string RoutingServiceId { get; set; } = "Routing";

    /// <summary>
    /// Default NAServer route layer name used for directions and route optimization.
    /// </summary>
    public string RoutingRouteLayerName { get; set; } = "Route";

    /// <summary>
    /// Default NAServer service-area layer name used for isochrone requests.
    /// </summary>
    public string RoutingServiceAreaLayerName { get; set; } = "ServiceArea";

    /// <summary>
    /// Default NAServer closest-facility layer name used for nearest-facility requests.
    /// </summary>
    public string RoutingClosestFacilityLayerName { get; set; } = "ClosestFacility";

    /// <summary>Default NAServer origin-destination cost matrix layer name.</summary>
    public string RoutingOriginDestinationLayerName { get; set; } = "ODCostMatrix";

    /// <summary>
    /// Default GeoServices GeometryServer service id used by the geometry client.
    /// </summary>
    public string GeometryServiceId { get; set; } = "Utilities/Geometry";

    /// <summary>Largest answer that the registered <see cref="FeatureServer.HonuaFeatureServerClient"/> keeps in memory, in bytes. The default is 64 MiB.</summary>
    public long FeatureServerMaxResponseBytes { get; set; } = FeatureServer.HonuaFeatureServerClientOptions.DefaultMaxResponseBytes;

    /// <summary>Default maximum static map image size in bytes read by <see cref="StaticMap.HonuaStaticMapClient"/>.</summary>
    public long StaticMapMaxResponseBytes { get; set; } = StaticMap.HonuaStaticMapClient.DefaultMaxResponseBytes;

    /// <summary>Default GeoServices PrintingTools GPServer service id used by <see cref="Printing.HonuaPrintingClient"/>.</summary>
    public string PrintingServiceId { get; set; } = Printing.HonuaPrintingClient.DefaultServiceId;

    /// <summary>Default maximum output artifact size in bytes read by <see cref="Printing.HonuaPrintingClient"/>.</summary>
    public long PrintingMaxResponseBytes { get; set; } = Printing.HonuaPrintingClient.DefaultMaxResponseBytes;

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua GeoServices");

    internal static void ValidateTimeout(TimeSpan timeout)
        => Honua.Sdk.Abstractions.HonuaClientOptionsValidation.ValidateTimeout(timeout, "Honua GeoServices");

    internal static bool RequiresHttpsForAuthentication(Uri? uri)
        => Honua.Sdk.Abstractions.Authentication.HonuaAuthenticationSupport.RequiresHttpsForAuthentication(uri);

    internal static bool IsLocalDevelopmentHttp(Uri uri)
        => Honua.Sdk.Abstractions.Authentication.HonuaAuthenticationSupport.IsLocalDevelopmentHttp(uri);
}
