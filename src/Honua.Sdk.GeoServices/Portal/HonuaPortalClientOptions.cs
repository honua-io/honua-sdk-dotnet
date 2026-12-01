// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.GeoServices.FeatureServer;

namespace Honua.Sdk.GeoServices.Portal;

/// <summary>Configuration options for the Honua Portal facade client.</summary>
public sealed class HonuaPortalClientOptions : Honua.Sdk.Abstractions.HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Optional pre-obtained Portal token attached to authenticated requests and propagated to opened FeatureServer clients.</summary>
    public string? Token { get; set; }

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
