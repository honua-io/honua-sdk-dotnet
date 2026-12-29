// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Admin.Exceptions;
using Honua.Sdk.Admin.Models;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Gets the style configuration for a layer.</summary>
    public async Task<LayerStyleResponse> GetLayerStyleAsync(int layerId, CancellationToken cancellationToken = default)
    {
        var data = await GetAsync<LayerStyleResponse>(
            $"{ApiPrefix}/metadata/layers/{layerId}/style",
            HonuaAdminJsonContext.Default.ApiResponseLayerStyleResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw new HonuaAdminOperationException("Server returned null style response.", "GetLayerStyle");
    }

    /// <summary>Updates the style configuration for a layer.</summary>
    public async Task<LayerStyleResponse> UpdateLayerStyleAsync(int layerId, LayerStyleUpdateRequest request, CancellationToken cancellationToken = default)
    {
        var data = await PutAsync<LayerStyleResponse>(
            $"{ApiPrefix}/metadata/layers/{layerId}/style",
            request,
            HonuaAdminJsonContext.Default.LayerStyleUpdateRequest,
            HonuaAdminJsonContext.Default.ApiResponseLayerStyleResponse,
            cancellationToken).ConfigureAwait(false);
        return data ?? throw HonuaAdminOperationException.ForWrite("Server returned null response.", "UpdateLayerStyle");
    }
}
