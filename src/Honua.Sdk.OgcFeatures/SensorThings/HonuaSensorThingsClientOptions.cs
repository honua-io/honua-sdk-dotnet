// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.OgcFeatures.SensorThings;

/// <summary>Configuration options for <see cref="HonuaSensorThingsClient"/>.</summary>
public sealed class HonuaSensorThingsClientOptions
{
    /// <summary>Base path where OGC SensorThings API v1.1 endpoints are mounted.</summary>
    public string BasePath { get; set; } = "/sta/v1.1";

    /// <summary>Maximum allowed response body size in bytes.</summary>
    public long MaxResponseBytes { get; set; } = 32L * 1024 * 1024;
}
