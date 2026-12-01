// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.Admin;

public sealed partial class HonuaAdminClient
{
    /// <summary>Gets the server configuration documentation as raw JSON.</summary>
    public async Task<JsonElement> GetConfigAsync(CancellationToken cancellationToken = default)
    {
        using var response = await _http.GetAsync(CreateRequestUri($"{ApiPrefix}/config"), cancellationToken).ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        await AdminHttpHelper.EnsureSuccessAsync(response, body, "Request failed").ConfigureAwait(false);

        return JsonSerializer.Deserialize(body, HonuaAdminJsonContext.Default.JsonElement);
    }
}
