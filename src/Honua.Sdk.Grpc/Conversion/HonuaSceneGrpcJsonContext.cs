// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Honua.Sdk.Grpc.Models;

namespace Honua.Sdk.Grpc.Conversion;

/// <summary>Source-generated JSON serialization context for credential-free gRPC scene discovery and resolution models.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(HonuaSceneExtent3D))]
[JsonSerializable(typeof(HonuaSceneGrpcListRequest))]
[JsonSerializable(typeof(HonuaSceneGrpcMetadata))]
[JsonSerializable(typeof(HonuaSceneGrpcListResponse))]
[JsonSerializable(typeof(HonuaSceneGrpcOperation))]
[JsonSerializable(typeof(HonuaSceneGrpcHttpDelivery))]
[JsonSerializable(typeof(HonuaSceneGrpcTileDelivery))]
[JsonSerializable(typeof(HonuaSceneGrpcResolvedEndpoint))]
[JsonSerializable(typeof(HonuaSceneGrpcResolution))]
[JsonSerializable(typeof(HonuaSceneSphereVolume))]
[JsonSerializable(typeof(HonuaSceneTileBoundingVolume))]
[JsonSerializable(typeof(HonuaSceneTileNode))]
[JsonSerializable(typeof(HonuaSceneTileStreamRequest))]
public sealed partial class HonuaSceneGrpcJsonContext : JsonSerializerContext
{
}
