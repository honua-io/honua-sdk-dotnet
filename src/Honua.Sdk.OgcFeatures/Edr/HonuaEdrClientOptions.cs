// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.OgcFeatures.Edr;

/// <summary>Configuration options for <see cref="HonuaEdrClient"/>.</summary>
public sealed class HonuaEdrClientOptions
{
    /// <summary>Base path where OGC API - EDR endpoints are mounted.</summary>
    public string BasePath { get; set; } = "/edr";

    /// <summary>Maximum allowed response body size in bytes.</summary>
    public long MaxResponseBytes { get; set; } = 32L * 1024 * 1024;
}
