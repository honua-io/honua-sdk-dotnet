// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.GeoServices.VectorTileServer;

/// <summary>Client interface for the Honua GeoServices <c>VectorTileServer</c> REST API.</summary>
public interface IHonuaVectorTileServerClient
{
    /// <summary>Gets service metadata and tiling scheme information for a VectorTileServer service.</summary>
    Task<VectorTileServerMetadata> GetServiceMetadataAsync(string serviceId, CancellationToken cancellationToken = default);

    /// <summary>Gets the root Mapbox GL style JSON document (<c>resources/styles/root.json</c>).</summary>
    Task<string> GetRootStyleJsonAsync(string serviceId, CancellationToken cancellationToken = default);

    /// <summary>Gets a style sub-resource JSON document under <c>resources/styles/{resourcePath}</c>.</summary>
    Task<string> GetStyleResourceAsync(string serviceId, string resourcePath, CancellationToken cancellationToken = default);

    /// <summary>Gets a sprite resource under <c>resources/sprites/{spriteResource}</c>.</summary>
    Task<VectorTileBinaryResource> GetSpriteResourceAsync(string serviceId, string spriteResource, CancellationToken cancellationToken = default);

    /// <summary>Gets a font glyph range PBF under <c>resources/fonts/{fontstack}/{range}.pbf</c>.</summary>
    Task<VectorTileBinaryResource> GetFontGlyphsAsync(string serviceId, VectorTileFontRangeRequest request, CancellationToken cancellationToken = default);

    /// <summary>Gets the root tile-availability map (<c>tilemap</c>).</summary>
    Task<VectorTileMapResponse> GetRootTileMapAsync(string serviceId, CancellationToken cancellationToken = default);

    /// <summary>Gets the tile-availability map for a specific tile block (<c>tilemap/{z}/{y}/{x}/{width}/{height}</c>).</summary>
    Task<VectorTileMapResponse> GetTileMapAsync(string serviceId, VectorTileMapRequest request, CancellationToken cancellationToken = default);

    /// <summary>Gets a protobuf Mapbox Vector Tile (<c>tile/{z}/{y}/{x}.pbf</c>).</summary>
    Task<VectorTileData> GetTileAsync(string serviceId, VectorTileCoordinates tile, CancellationToken cancellationToken = default);
}
