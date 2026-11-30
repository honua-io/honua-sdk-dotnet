// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Coverages;

/// <summary>Configuration options for the Honua OGC API Coverages client.</summary>
public sealed class HonuaCoveragesClientOptions : HonuaCoverageClientOptionsBase
{
    /// <summary>Server-relative OGC API Coverages base path, defaulting to <c>/ogc/coverages</c>.</summary>
    public string CoveragesApiPath { get; set; } = "/ogc/coverages";

    internal static void Validate(HonuaCoveragesClientOptions options)
    {
        HonuaClientOptionsValidation.ValidateBaseAddress(options.BaseAddress, "Honua OGC API Coverages");
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua OGC API Coverages");
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua OGC API Coverages");
}
