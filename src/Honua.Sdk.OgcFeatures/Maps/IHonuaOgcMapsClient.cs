// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.OgcFeatures.Maps.Models;

namespace Honua.Sdk.OgcFeatures.Maps;

/// <summary>Client interface for OGC API Maps landing metadata, conformance, and map rendering.</summary>
public interface IHonuaOgcMapsClient
{
    /// <summary>Retrieves the OGC API Maps landing page metadata.</summary>
    Task<OgcMapsLandingPage> GetLandingPageAsync(CancellationToken cancellationToken = default);

    /// <summary>Retrieves the OGC API Maps conformance declaration.</summary>
    Task<OgcMapsConformance> GetConformanceAsync(CancellationToken cancellationToken = default);

    /// <summary>Renders a dataset-level map image across one or more collections.</summary>
    Task<OgcMapImage> GetMapAsync(OgcMapRequest? request = null, CancellationToken cancellationToken = default);

    /// <summary>Renders a map image for a specific collection and optional style.</summary>
    Task<OgcMapImage> GetCollectionMapAsync(
        string collectionId,
        OgcMapRequest? request = null,
        CancellationToken cancellationToken = default);
}
