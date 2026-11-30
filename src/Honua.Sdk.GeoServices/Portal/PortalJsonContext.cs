// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;
using Honua.Sdk.GeoServices.Portal.Models;

namespace Honua.Sdk.GeoServices.Portal;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(GenerateTokenWireResponse))]
[JsonSerializable(typeof(PortalInfo))]
[JsonSerializable(typeof(PortalAuthInfo))]
[JsonSerializable(typeof(PortalSelf))]
[JsonSerializable(typeof(PortalUser))]
[JsonSerializable(typeof(PortalHelperServices))]
[JsonSerializable(typeof(PortalHelperService))]
[JsonSerializable(typeof(PortalSearchResponse))]
[JsonSerializable(typeof(PortalSharingItem))]
[JsonSerializable(typeof(JsonElement))]
internal sealed partial class PortalJsonContext : JsonSerializerContext
{
}

internal sealed class GenerateTokenWireResponse
{
    [JsonPropertyName("token")]
    public string? Token { get; init; }

    [JsonPropertyName("expires")]
    public long? Expires { get; init; }

    [JsonPropertyName("ssl")]
    public bool? Ssl { get; init; }
}
