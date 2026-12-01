// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.OgcFeatures.Wms;

/// <summary>AOT-safe OGC WMS 1.3.0 / 1.1.1 client supporting <c>GetCapabilities</c>, <c>GetMap</c>, and <c>GetFeatureInfo</c>.</summary>
public interface IHonuaWmsClient
{
    /// <summary>Fetches and parses WMS <c>GetCapabilities</c> XML for a Honua service.</summary>
    Task<WmsCapabilities> GetCapabilitiesAsync(
        string serviceId,
        string? version = null,
        CancellationToken cancellationToken = default);

    /// <summary>Renders a map image via WMS <c>GetMap</c>.</summary>
    Task<WmsMapImage> GetMapAsync(
        string serviceId,
        WmsGetMapRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Queries feature attributes at a pixel coordinate via WMS <c>GetFeatureInfo</c>.</summary>
    Task<WmsFeatureInfoResult> GetFeatureInfoAsync(
        string serviceId,
        WmsGetFeatureInfoRequest request,
        CancellationToken cancellationToken = default);
}
