// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Cog;
using Honua.Sdk.Grpc;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.Processes;

namespace Honua.Sdk;

/// <summary>Unified front-door facade over Honua layer sources and protocol clients.</summary>
public interface IHonuaClient
{
    /// <summary>Protocol-neutral source factory backing <see cref="Layer"/> and <see cref="Collection"/>.</summary>
    IHonuaSourceFactory Sources { get; }

    /// <summary>Native gRPC feature client for high-throughput queries, streaming, and edits.</summary>
    IHonuaGrpcClient Grpc { get; }

    /// <summary>Admin REST client for services, layers, connections, styles, and operations.</summary>
    IHonuaAdminClient Admin { get; }

    /// <summary>Catalog discovery client for inspecting published Honua services and collections.</summary>
    IHonuaCatalogClient Catalog { get; }

    /// <summary>OGC API Processes client for geoprocessing jobs and fluent vector/raster chains.</summary>
    IHonuaProcessesClient Processes { get; }

    /// <summary>Cloud-Optimized GeoTIFF (COG) managed tile and raster data client.</summary>
    IHonuaCogClient Cog { get; }

    /// <summary>OGC API Features client for standards-based feature collections.</summary>
    IHonuaOgcFeaturesClient OgcFeatures { get; }

    /// <summary>Opens a feature layer source (preferring native gRPC when registered).</summary>
    IHonuaSource Layer(string serviceId, int layerId, string? protocol = null);

    /// <summary>Opens an OGC API Features collection source.</summary>
    IHonuaSource Collection(string collectionId);

    /// <summary>Opens a feature source from an explicit protocol descriptor.</summary>
    IHonuaSource FromDescriptor(SourceDescriptor descriptor);
}
