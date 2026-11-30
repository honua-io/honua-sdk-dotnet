// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Scenes;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters = [typeof(JsonStringEnumConverter<HonuaSceneAssetSessionStatus>), typeof(JsonStringEnumConverter<HonuaSceneCredentialTransportKind>)])]
[JsonSerializable(typeof(HonuaSceneCatalogSummary))]
[JsonSerializable(typeof(IReadOnlyList<HonuaSceneCatalogSummary>))]
[JsonSerializable(typeof(HonuaSceneCatalogMetadata))]
[JsonSerializable(typeof(HonuaSceneCatalogResolution))]
[JsonSerializable(typeof(HonuaSceneResolvedEndpoint))]
[JsonSerializable(typeof(HonuaSceneAccessSessionAffordance))]
[JsonSerializable(typeof(HonuaSceneAssetScope))]
[JsonSerializable(typeof(HonuaSceneAssetSessionSnapshot))]
internal sealed partial class HonuaSceneCatalogJsonContext : JsonSerializerContext
{
}
