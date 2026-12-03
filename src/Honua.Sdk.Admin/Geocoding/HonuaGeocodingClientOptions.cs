// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Admin.Geocoding;

/// <summary>Data-plane configuration options for <see cref="HonuaGeocodingClient"/> independent of admin options.</summary>
public sealed class HonuaGeocodingClientOptions : HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Default geocode locator service name (<c>World</c>).</summary>
    public const string DefaultLocatorName = "World";

    /// <summary>Geocode locator service name routed under <c>/rest/services/{LocatorName}/GeocodeServer</c>.</summary>
    public string LocatorName { get; set; } = DefaultLocatorName;

    internal static void Validate(HonuaGeocodingClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ValidateBaseAddress(options.BaseAddress);
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua Geocoding");
        if (string.IsNullOrWhiteSpace(options.LocatorName))
        {
            throw new HonuaConfigurationException("Honua Geocoding LocatorName must not be empty.");
        }
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua Geocoding");
}
