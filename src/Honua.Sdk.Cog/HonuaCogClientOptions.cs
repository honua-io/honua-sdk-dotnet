// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Cog.Models;

namespace Honua.Sdk.Cog;

/// <summary>Configuration options for the Honua Cloud-Optimized GeoTIFF (COG) client.</summary>
public sealed class HonuaCogClientOptions : HonuaClientOptionsBase, IHonuaAuthenticationOptions, IHonuaMutableAuthenticationOptions
{
    /// <summary>Server-relative base path for managed cloud raster tile routes, defaulting to <c>/api/v1/cloud-rasters</c>.</summary>
    public string CloudRastersApiPath { get; set; } = "/api/v1/cloud-rasters";

    /// <summary>Default transfer limits applied to direct Range sessions opened from this client.</summary>
    public HonuaCogTransferLimits TransferLimits { get; set; } = new();

    /// <summary>API key for authentication.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Optional API key provider invoked before each request.</summary>
    public Func<CancellationToken, Task<string?>>? ApiKeyProvider { get; set; }

    /// <summary>Bearer token for authentication.</summary>
    public string? BearerToken { get; set; }

    /// <summary>Optional bearer token provider invoked before each request.</summary>
    public Func<CancellationToken, Task<string?>>? BearerTokenProvider { get; set; }

    /// <summary>Optional request-aware access token provider taking precedence over bearer token settings.</summary>
    public IHonuaAccessTokenProvider? AccessTokenProvider { get; set; }

    /// <summary>Default OAuth or OIDC scopes requested by the COG client.</summary>
    public IReadOnlyList<string> AuthenticationScopes { get; set; } = Array.Empty<string>();

    /// <summary>Default OAuth or OIDC audience or resource requested by the COG client.</summary>
    public string? AuthenticationAudience { get; set; }

    /// <summary>Optional sanitized authentication diagnostics callback.</summary>
    public HonuaAuthenticationDiagnosticHandler? AuthenticationDiagnostics { get; set; }

    internal static void Validate(HonuaCogClientOptions options)
    {
        HonuaClientOptionsValidation.ValidateBaseAddress(options.BaseAddress, "Honua COG");
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua COG");
        ArgumentNullException.ThrowIfNull(options.TransferLimits);
        options.TransferLimits.Validate();
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua COG");
}
