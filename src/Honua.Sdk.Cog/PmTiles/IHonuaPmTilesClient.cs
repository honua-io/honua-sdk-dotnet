// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.Cog.PmTiles;

/// <summary>Pure .NET, AOT-safe PMTiles v3 HTTP Range reader supporting direct archive URLs and Honua managed proxy artifacts.</summary>
public interface IHonuaPmTilesClient
{
    /// <summary>Reads and parses the 127-byte PMTiles v3 header from a direct archive URL.</summary>
    Task<PmTilesHeader> GetHeaderAsync(Uri archiveUrl, CancellationToken cancellationToken = default);

    /// <summary>Reads and parses the 127-byte PMTiles v3 header for a Honua managed PMTiles artifact.</summary>
    Task<PmTilesHeader> GetHeaderAsync(string artifactId, CancellationToken cancellationToken = default);

    /// <summary>Reads and parses the JSON metadata section from a direct PMTiles archive URL.</summary>
    Task<JsonElement> GetMetadataAsync(Uri archiveUrl, CancellationToken cancellationToken = default);

    /// <summary>Reads and parses the JSON metadata section for a Honua managed PMTiles artifact.</summary>
    Task<JsonElement> GetMetadataAsync(string artifactId, CancellationToken cancellationToken = default);

    /// <summary>Reads a single tile by Z/X/Y coordinates from a direct PMTiles archive URL, returning <c>null</c> if absent.</summary>
    Task<PmTilesTileResponse?> GetTileAsync(Uri archiveUrl, PmTilesTileRequest request, CancellationToken cancellationToken = default);

    /// <summary>Reads a single tile by Z/X/Y coordinates from a Honua managed PMTiles artifact, returning <c>null</c> if absent.</summary>
    Task<PmTilesTileResponse?> GetTileAsync(string artifactId, PmTilesTileRequest request, CancellationToken cancellationToken = default);
}
