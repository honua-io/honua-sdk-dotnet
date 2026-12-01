// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.GeoServices.VectorTileServer;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(VectorTileServerMetadata))]
[JsonSerializable(typeof(VectorTileInfo))]
[JsonSerializable(typeof(VectorTileOrigin))]
[JsonSerializable(typeof(VectorTileSpatialReference))]
[JsonSerializable(typeof(VectorTileLevelOfDetail))]
[JsonSerializable(typeof(VectorTileExtent))]
[JsonSerializable(typeof(VectorTileMapResponse))]
[JsonSerializable(typeof(VectorTileMapLocation))]
internal sealed partial class VectorTileServerJsonContext : JsonSerializerContext
{
}
