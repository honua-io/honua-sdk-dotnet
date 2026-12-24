// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.GeoServices.FeatureServer.Models;

internal sealed record GeoJsonQueryDocument(
    [property: JsonPropertyName("features")] IReadOnlyList<GeoJsonQueryFeature>? Features,
    [property: JsonPropertyName("exceededTransferLimit")] bool ExceededTransferLimit,
    [property: JsonPropertyName("properties")] GeoJsonQueryProperties? Properties)
{
    // Some sources write the paging flag on the collection, others inside its properties.
    public FeatureServerQueryResponse ToQueryResponse() => new()
    {
        Features = Features?.Select(feature => feature.ToFeature()).ToList(),
        ExceededTransferLimit = ExceededTransferLimit || Properties?.ExceededTransferLimit is true,
    };
}

internal sealed record GeoJsonQueryProperties(
    [property: JsonPropertyName("exceededTransferLimit")] bool ExceededTransferLimit);

internal sealed record GeoJsonQueryFeature(
    [property: JsonPropertyName("id")] JsonElement? Id,
    [property: JsonPropertyName("properties")] Dictionary<string, JsonElement>? Properties,
    [property: JsonPropertyName("geometry")] JsonElement? Geometry)
{
    public FeatureServerFeature ToFeature() => new()
    {
        Id = Id?.ToString(),
        Attributes = Properties,
        Geometry = Geometry,
    };
}
