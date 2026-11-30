// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Coverages.Wcs;

/// <summary>Configuration options for the Honua OGC WCS 2.0 client.</summary>
public sealed class HonuaWcsClientOptions : HonuaCoverageClientOptionsBase
{
    /// <summary>Server-relative WCS endpoint path or template, defaulting to <c>/ogc/wcs/{serviceId}</c>.</summary>
    public string EndpointPathTemplate { get; set; } = "/ogc/wcs/{serviceId}";

    /// <summary>Optional default service identifier substituted for <c>{serviceId}</c>.</summary>
    public string? DefaultServiceId { get; set; }

    internal static void Validate(HonuaWcsClientOptions options)
    {
        HonuaClientOptionsValidation.ValidateBaseAddress(options.BaseAddress, "Honua WCS");
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua WCS");
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua WCS");
}
