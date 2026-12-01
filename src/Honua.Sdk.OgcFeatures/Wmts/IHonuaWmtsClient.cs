// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.OgcFeatures.Wmts;

/// <summary>AOT-safe OGC WMTS 1.0.0 client supporting <c>GetCapabilities</c> and <c>GetTile</c>.</summary>
public interface IHonuaWmtsClient
{
    /// <summary>Fetches and parses WMTS 1.0.0 <c>GetCapabilities</c> XML for a Honua service.</summary>
    Task<WmtsCapabilities> GetCapabilitiesAsync(
        string serviceId,
        CancellationToken cancellationToken = default);

    /// <summary>Fetches a single raster tile via WMTS 1.0.0 <c>GetTile</c>.</summary>
    Task<WmtsTileResult> GetTileAsync(
        string serviceId,
        WmtsGetTileRequest request,
        CancellationToken cancellationToken = default);
}
