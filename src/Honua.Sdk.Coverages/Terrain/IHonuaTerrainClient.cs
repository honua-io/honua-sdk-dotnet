// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Coverages.Terrain;

/// <summary>Client interface for Honua Terrain-RGB and Cesium Quantized-Mesh elevation endpoints.</summary>
public interface IHonuaTerrainClient
{
    /// <summary>Gets Terrain-RGB TileJSON metadata (<c>GET /terrain/{datasetId}/tile.json</c>).</summary>
    Task<TerrainMetadataResponse> GetTerrainRgbMetadataAsync(string datasetId, CancellationToken cancellationToken = default);

    /// <summary>Gets a Terrain-RGB PNG elevation tile (<c>GET /terrain/{datasetId}/{z}/{x}/{y}.png</c>).</summary>
    Task<TerrainTileResponse> GetTerrainRgbTileAsync(string datasetId, TerrainTileRequest tile, CancellationToken cancellationToken = default);

    /// <summary>Gets Cesium Quantized-Mesh <c>layer.json</c> metadata (<c>GET /terrain/{datasetId}/layer.json</c>).</summary>
    Task<QuantizedMeshLayerMetadataResponse> GetQuantizedMeshMetadataAsync(string datasetId, CancellationToken cancellationToken = default);

    /// <summary>Gets a Cesium Quantized-Mesh binary elevation tile (<c>GET /terrain/{datasetId}/{z}/{x}/{y}.terrain</c>).</summary>
    Task<TerrainTileResponse> GetQuantizedMeshTileAsync(string datasetId, QuantizedMeshTileRequest tile, CancellationToken cancellationToken = default);

    /// <summary>Fetches a Quantized-Mesh tile and parses its 88-byte elevation header.</summary>
    Task<QuantizedMeshHeader> GetQuantizedMeshHeaderAsync(string datasetId, QuantizedMeshTileRequest tile, CancellationToken cancellationToken = default);
}
