// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.Tiles.Models;

namespace Honua.Sdk.OgcFeatures.Tiles;

/// <summary>
/// Client for the Honua OGC API Tiles surface (<c>/ogc/tiles</c>).
/// </summary>
public interface IHonuaOgcTilesClient
{
    /// <summary>
    /// Lists the tilesets for a collection
    /// (<c>GET /ogc/tiles/collections/{collectionId}/tiles</c>).
    /// </summary>
    Task<OgcTileSetsList> ListCollectionTilesetsAsync(
        string collectionId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Fetches one tile
    /// (<c>GET /ogc/tiles/collections/{collectionId}/tiles/{tileMatrixSetId}/{tileMatrix}/{tileRow}/{tileCol}</c>).
    /// </summary>
    Task<OgcTile> GetTileAsync(
        string collectionId,
        string tileMatrixSetId,
        int tileMatrix,
        int tileRow,
        int tileCol,
        OgcTileFormat format = OgcTileFormat.Vector,
        CancellationToken cancellationToken = default);
}
