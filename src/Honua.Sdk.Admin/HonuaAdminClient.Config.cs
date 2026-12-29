// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Http;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Gets the server configuration documentation as raw JSON.</summary>
    public async Task<JsonElement> GetConfigAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetOrFailAsync(CreateRequestUri($"{ApiPrefix}/config"), cancellationToken).ConfigureAwait(false);
        var body = await BoundedHttpContentReader.ReadResponseStringAsync(response, cancellationToken).ConfigureAwait(false);
        AdminHttpHelper.EnsureSuccess(response, body, "Request failed");

        return AdminHttpHelper.Json.ReadOrDefault(body, HonuaAdminJsonContext.Default.JsonElement, "Admin API response");
    }
}
