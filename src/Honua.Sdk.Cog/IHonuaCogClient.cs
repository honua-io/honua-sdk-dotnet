// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Cog.Models;

namespace Honua.Sdk.Cog;

/// <summary>Client contract for Honua managed Cloud-Optimized GeoTIFF (COG) tile serving and Range sessions.</summary>
public interface IHonuaCogClient : IHonuaRasterDataClient
{
    /// <summary>Fetches a managed COG tile from <c>GET /api/v1/cloud-rasters/{id}/tiles/{tms}/{z}/{x}/{y}.{format}</c>.</summary>
    Task<CogTileResponse> GetTileAsync(
        long cloudRasterId,
        CogTileRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Opens a bounded direct HTTP Range session against an HTTP(S) COG URL.</summary>
    HonuaCogSession OpenSession(Uri cogUri, HonuaCogSessionOptions? options = null);

    /// <summary>Opens a session bound to a Honua-managed cloud raster for direct tile requests.</summary>
    HonuaCogSession OpenCloudRasterSession(long cloudRasterId, HonuaCogSessionOptions? options = null);

    /// <summary>Evaluates parsed COG metadata against Honua's managed direct-serve support matrix.</summary>
    CogSupportEvaluation CheckSupport(CogMetadata metadata, CogTileOutputFormat format = CogTileOutputFormat.Png);
}
