// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.Styles.Models;

namespace Honua.Sdk.OgcFeatures.Styles;

/// <summary>
/// Client for the Honua OGC API - Styles surface (<c>/ogc/styles</c>), keyed by
/// <c>styleId</c>. This is the canonical styles client; the
/// per-layer admin styles client (<c>IHonuaAdminStylesClient</c>) keyed by
/// <c>layerId</c> remains a back-compat alias for editing a layer's default style.
/// </summary>
public interface IHonuaOgcStylesClient
{
    /// <summary>
    /// Lists the styles available on the server (<c>GET /ogc/styles</c>).
    /// </summary>
    Task<OgcStylesList> ListStylesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets a stylesheet (<c>GET /ogc/styles/{styleId}</c>), content-negotiated by
    /// the requested <paramref name="encoding"/> via the <c>Accept</c> header.
    /// </summary>
    Task<OgcStylesheet> GetStylesheetAsync(
        string styleId,
        OgcStyleEncoding encoding = OgcStyleEncoding.MapboxStyle,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets descriptive metadata for a style
    /// (<c>GET /ogc/styles/{styleId}/metadata</c>).
    /// </summary>
    Task<OgcStyleMetadata> GetStyleMetadataAsync(
        string styleId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Updates a style's MapLibre stylesheet (<c>PUT /ogc/styles/{styleId}</c>),
    /// requiring the <c>manage-styles</c> capability. The body is sent as
    /// <c>application/vnd.mapbox.style+json</c>.
    /// </summary>
    Task UpdateStyleAsync(
        string styleId,
        string mapLibreStyleJson,
        bool strict = false,
        CancellationToken cancellationToken = default);
}
