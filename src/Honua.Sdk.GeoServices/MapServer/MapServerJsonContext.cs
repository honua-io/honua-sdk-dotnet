// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.GeoServices.MapServer;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(MapServerServiceInfo))]
[JsonSerializable(typeof(MapServerExportImageMetadata))]
[JsonSerializable(typeof(MapServerIdentifyResponse))]
[JsonSerializable(typeof(MapServerFindResponse))]
[JsonSerializable(typeof(MapServerLegendResponse))]
internal sealed partial class MapServerJsonContext : JsonSerializerContext;
