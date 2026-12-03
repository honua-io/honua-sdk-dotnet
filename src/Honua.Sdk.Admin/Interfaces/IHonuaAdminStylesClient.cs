// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

/// <summary>Deprecated layer-keyed style read and update over the admin metadata API; use <c>IHonuaOgcStylesClient</c> instead.</summary>
public interface IHonuaAdminStylesClient
{
    /// <summary>Gets the style for a layer (deprecated; use <c>IHonuaOgcStylesClient.GetStylesheetAsync</c>).</summary>
    Task<LayerStyleResponse> GetLayerStyleAsync(int layerId, CancellationToken cancellationToken = default);

    /// <summary>Updates the style for a layer (deprecated; use <c>IHonuaOgcStylesClient.UpdateStyleAsync</c>).</summary>
    Task<LayerStyleResponse> UpdateLayerStyleAsync(int layerId, LayerStyleUpdateRequest request, CancellationToken cancellationToken = default);
}
