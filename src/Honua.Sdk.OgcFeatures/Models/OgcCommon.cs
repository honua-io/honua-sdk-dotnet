// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.OgcFeatures.Models;

/// <summary>
/// A link in an OGC API response (RFC 8288).
/// </summary>
public sealed class OgcLink
{
    /// <summary>The link target URI.</summary>
    [JsonPropertyName("href")]
    public string Href { get; init; } = string.Empty;

    /// <summary>The link relation type.</summary>
    [JsonPropertyName("rel")]
    public string? Rel { get; init; }

    /// <summary>The media type of the linked resource.</summary>
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    /// <summary>A human-readable title for the link.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }
}

/// <summary>
/// Output format for OGC Features queries.
/// </summary>
public enum OgcFeaturesFormat
{
    /// <summary>GeoJSON (default).</summary>
    GeoJson,

    /// <summary>Plain JSON.</summary>
    Json,

    /// <summary>HTML representation.</summary>
    Html,

    /// <summary>GML output.</summary>
    Gml,

    /// <summary>CSV output.</summary>
    Csv,

    /// <summary>FlatGeobuf output.</summary>
    FlatGeobuf,

    /// <summary>GeoParquet output (<c>f=parquet</c>); streamed raw without SDK-side decoding via <see cref="IHonuaOgcFeaturesClient.GetItemsStreamAsync(string, OgcFeaturesFormat, CancellationToken)"/>.</summary>
    Parquet,

    /// <summary>Apache Arrow IPC stream (GeoArrow) output (<c>f=arrow</c>); streamed raw without SDK-side decoding via <see cref="IHonuaOgcFeaturesClient.GetItemsStreamAsync(string, OgcFeaturesFormat, CancellationToken)"/>.</summary>
    Arrow
}
