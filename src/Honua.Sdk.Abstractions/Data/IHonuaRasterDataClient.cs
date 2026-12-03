// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions.Data;

/// <summary>
/// Provider-neutral raster data client contract.
/// </summary>
public interface IHonuaRasterDataClient
{
    /// <summary>Stable provider name for diagnostics and adapter selection.</summary>
    string ProviderName { get; }

    /// <summary>Provider capabilities for raster data operations.</summary>
    RasterDataCapabilities RasterCapabilities { get; }

    /// <summary>
    /// Gets raster dataset metadata.
    /// </summary>
    Task<RasterDatasetMetadata> GetRasterMetadataAsync(RasterMetadataRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Computes raster coverage statistics for an extent or area of interest.
    /// </summary>
    Task<RasterCoverageStatisticsResponse> GetCoverageStatisticsAsync(
        RasterCoverageStatisticsRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Reads the raster cells inside a bounding box at a target pixel size; the caller disposes the result stream.</summary>
    Task<RasterWindowReadResult> ReadWindowAsync(
        RasterWindowReadRequest request,
        CancellationToken cancellationToken = default);
}
