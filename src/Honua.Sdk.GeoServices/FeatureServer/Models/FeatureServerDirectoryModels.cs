// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.GeoServices.FeatureServer.Models;

/// <summary>Response from a GeoServices REST services directory endpoint.</summary>
public sealed class FeatureServerServiceDirectory
{
    /// <summary>Subfolder names published under the directory.</summary>
    [JsonPropertyName("folders")]
    public IReadOnlyList<string>? Folders { get; init; }

    /// <summary>Services published directly under the directory.</summary>
    [JsonPropertyName("services")]
    public IReadOnlyList<FeatureServerServiceSummary>? Services { get; init; }
}

/// <summary>Summary entry for a service in a GeoServices REST services directory.</summary>
public sealed class FeatureServerServiceSummary
{
    /// <summary>Service name, including any folder prefix (for example <c>Utilities/Water</c>).</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>Service type (for example <c>FeatureServer</c> or <c>MapServer</c>).</summary>
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;
}

/// <summary>A discovered layer returned by anonymous GeoServices directory traversal.</summary>
public sealed record FeatureServerDiscoveredLayer
{
    /// <summary>Service id including any folder prefix.</summary>
    public required string ServiceId { get; init; }

    /// <summary>Service type (for example <c>FeatureServer</c> or <c>MapServer</c>).</summary>
    public required string ServiceType { get; init; }

    /// <summary>Numeric layer index within the service.</summary>
    public required int LayerId { get; init; }

    /// <summary>Layer display name.</summary>
    public required string Name { get; init; }

    /// <summary>Geometry type advertised by the service summary, if present.</summary>
    public string? GeometryType { get; init; }
}
