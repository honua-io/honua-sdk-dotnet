// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Coverages.Terrain;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(TerrainMetadataResponse))]
[JsonSerializable(typeof(TerrainEncodingMetadata))]
[JsonSerializable(typeof(TerrainSourceMetadata))]
[JsonSerializable(typeof(TerrainExtentMetadata))]
[JsonSerializable(typeof(TerrainNoDataMetadata))]
[JsonSerializable(typeof(TerrainCoverageMetadata))]
[JsonSerializable(typeof(TerrainCapabilitiesMetadata))]
[JsonSerializable(typeof(TerrainCapabilityStatus))]
[JsonSerializable(typeof(TerrainLinkMetadata))]
[JsonSerializable(typeof(QuantizedMeshLayerMetadataResponse))]
[JsonSerializable(typeof(QuantizedMeshTileRange))]
internal sealed partial class TerrainJsonContext : JsonSerializerContext
{
}
