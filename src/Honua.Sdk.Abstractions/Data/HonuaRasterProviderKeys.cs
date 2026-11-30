// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Data;

/// <summary>Canonical keyed dependency-injection service keys for <see cref="IHonuaRasterDataClient"/> providers.</summary>
public static class HonuaRasterProviderKeys
{
    /// <summary>Keyed DI service key for the OGC API Coverages raster provider.</summary>
    public const string Coverages = "coverages";

    /// <summary>Keyed DI service key for the OGC WCS 2.0 raster provider.</summary>
    public const string Wcs = "wcs";

    /// <summary>Keyed DI service key for the GeoServices ImageServer raster provider.</summary>
    public const string ImageServer = "imageserver";
}
