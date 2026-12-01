// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.GeoServices.FeatureServer;

namespace Honua.Sdk.GeoServices.Portal;

/// <summary>Configuration options for the Honua Portal facade client.</summary>
public sealed class HonuaPortalClientOptions : HonuaClientOptionsBase, IHonuaAuthenticationOptions, IHonuaMutableAuthenticationOptions
{
    /// <summary>Optional pre-obtained Portal token attached to authenticated requests and propagated to opened FeatureServer clients.</summary>
    public string? Token { get; set; }

    /// <summary>API key for authentication when no Portal token is active.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Optional API key provider invoked before each request when no Portal token is active.</summary>
    public Func<CancellationToken, Task<string?>>? ApiKeyProvider { get; set; }

    /// <summary>Bearer token for authentication when no Portal token is active.</summary>
    public string? BearerToken { get; set; }

    /// <summary>Optional bearer token provider invoked before each request when no Portal token is active.</summary>
    public Func<CancellationToken, Task<string?>>? BearerTokenProvider { get; set; }

    /// <summary>Optional request-aware access token provider used when no Portal token is active.</summary>
    public IHonuaAccessTokenProvider? AccessTokenProvider { get; set; }

    /// <summary>Default OAuth/OIDC scopes requested by fallback authentication providers.</summary>
    public IReadOnlyList<string> AuthenticationScopes { get; set; } = Array.Empty<string>();

    /// <summary>Default OAuth/OIDC audience or resource requested by fallback authentication providers.</summary>
    public string? AuthenticationAudience { get; set; }

    /// <summary>Optional sanitized authentication diagnostics callback.</summary>
    public HonuaAuthenticationDiagnosticHandler? AuthenticationDiagnostics { get; set; }

    /// <summary>Maximum number of bytes read from a Portal JSON or error response body, defaulting to 64 MiB.</summary>
    public long MaxResponseBytes { get; set; } = HonuaFeatureServerClientOptions.DefaultMaxResponseBytes;

    internal PortalAddress ValidateAndResolveAddress(Uri? fallbackBaseAddress = null)
    {
        var address = PortalAddress.ParseForOptions(BaseAddress ?? fallbackBaseAddress);
        HonuaClientOptionsValidation.ValidateTimeout(Timeout, "Honua Portal");
        if (MaxResponseBytes <= 0)
        {
            throw new HonuaConfigurationException("Honua Portal MaxResponseBytes must be greater than zero.");
        }

        if ((!string.IsNullOrWhiteSpace(Token) || HonuaAuthenticationSupport.HasCredentialSource(this)) &&
            HonuaAuthenticationSupport.RequiresHttpsForAuthentication(address.SharingRestAddress))
        {
            throw new HonuaConfigurationException(HonuaAuthenticationSupport.InsecureTransportRejectedMessage);
        }

        return address;
    }
}
