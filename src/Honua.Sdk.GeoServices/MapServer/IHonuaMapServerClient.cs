// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.GeoServices.MapServer;

/// <summary>AOT-safe typed client for GeoServices REST MapServer endpoints (<c>/rest/services/{serviceId}/MapServer</c>).</summary>
public interface IHonuaMapServerClient
{
    /// <summary>Fetches MapServer service metadata (<c>GET /rest/services/{serviceId}/MapServer?f=json</c>).</summary>
    Task<MapServerServiceInfo> GetServiceInfoAsync(string serviceId, CancellationToken cancellationToken = default);

    /// <summary>Renders a map image or export metadata (<c>/rest/services/{serviceId}/MapServer/export</c>).</summary>
    Task<MapServerExportResult> ExportMapAsync(
        string serviceId,
        MapServerExportRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Identifies features intersecting a map geometry (<c>/rest/services/{serviceId}/MapServer/identify</c>).</summary>
    Task<MapServerIdentifyResponse> IdentifyAsync(
        string serviceId,
        MapServerIdentifyRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Searches layer attributes for text matches (<c>/rest/services/{serviceId}/MapServer/find</c>).</summary>
    Task<MapServerFindResponse> FindAsync(
        string serviceId,
        MapServerFindRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Fetches legend swatches and labels for service layers (<c>/rest/services/{serviceId}/MapServer/legend</c>).</summary>
    Task<MapServerLegendResponse> GetLegendAsync(
        string serviceId,
        MapServerLegendRequest? request = null,
        CancellationToken cancellationToken = default);

    /// <summary>Fetches a cached raster map tile (<c>GET /rest/services/{serviceId}/MapServer/tile/{z}/{y}/{x}</c>).</summary>
    Task<MapServerTileResult> GetTileAsync(
        string serviceId,
        MapServerTileRequest request,
        CancellationToken cancellationToken = default);
}
