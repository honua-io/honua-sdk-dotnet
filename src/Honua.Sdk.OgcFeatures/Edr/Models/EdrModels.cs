// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.OgcFeatures.Edr.Models;

/// <summary>Link entry in an OGC API - EDR document.</summary>
public sealed record EdrLink
{
    /// <summary>Target URL of the link.</summary>
    [JsonPropertyName("href")]
    public string Href { get; init; } = string.Empty;

    /// <summary>Link relation type.</summary>
    [JsonPropertyName("rel")]
    public string? Rel { get; init; }

    /// <summary>Media type of the linked resource.</summary>
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    /// <summary>Human-readable link title.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }
}

/// <summary>OGC API - EDR landing page document.</summary>
public sealed record EdrLandingPage
{
    /// <summary>Service title.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    /// <summary>Service description.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Navigation links.</summary>
    [JsonPropertyName("links")]
    public IReadOnlyList<EdrLink> Links { get; init; } = [];
}

/// <summary>OGC API - EDR conformance declaration.</summary>
public sealed record EdrConformance
{
    /// <summary>Conformance class URIs implemented by the server.</summary>
    [JsonPropertyName("conformsTo")]
    public IReadOnlyList<string> ConformsTo { get; init; } = [];
}

/// <summary>OGC API - EDR collections listing.</summary>
public sealed record EdrCollections
{
    /// <summary>Available EDR collections.</summary>
    [JsonPropertyName("collections")]
    public IReadOnlyList<EdrCollection> Collections { get; init; } = [];

    /// <summary>Collection listing links.</summary>
    [JsonPropertyName("links")]
    public IReadOnlyList<EdrLink> Links { get; init; } = [];
}

/// <summary>Metadata for a single OGC API - EDR collection.</summary>
public sealed record EdrCollection
{
    /// <summary>Collection identifier.</summary>
    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    /// <summary>Human-readable title.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    /// <summary>Collection description.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Collection links.</summary>
    [JsonPropertyName("links")]
    public IReadOnlyList<EdrLink> Links { get; init; } = [];

    /// <summary>Supported query families for this collection.</summary>
    [JsonPropertyName("data_queries")]
    public EdrDataQueries? DataQueries { get; init; }

    /// <summary>Supported CRS identifiers.</summary>
    [JsonPropertyName("crs")]
    public IReadOnlyList<string> Crs { get; init; } = [];

    /// <summary>Supported output media types.</summary>
    [JsonPropertyName("output_formats")]
    public IReadOnlyList<string> OutputFormats { get; init; } = [];

    /// <summary>Parameters exposed by this collection.</summary>
    [JsonPropertyName("parameter_names")]
    public IReadOnlyDictionary<string, EdrParameter> ParameterNames { get; init; } =
        new Dictionary<string, EdrParameter>(StringComparer.Ordinal);
}

/// <summary>Supported query families for an EDR collection.</summary>
public sealed record EdrDataQueries
{
    /// <summary>Point time-series position query metadata.</summary>
    [JsonPropertyName("position")]
    public EdrDataQuery? Position { get; init; }

    /// <summary>Area/subset cube query metadata.</summary>
    [JsonPropertyName("cube")]
    public EdrDataQuery? Cube { get; init; }
}

/// <summary>Wrapper for an EDR query link.</summary>
public sealed record EdrDataQuery
{
    /// <summary>Link describing the query endpoint.</summary>
    [JsonPropertyName("link")]
    public EdrQueryLink? Link { get; init; }
}

/// <summary>Query endpoint link metadata.</summary>
public sealed record EdrQueryLink
{
    /// <summary>Target href of the query endpoint.</summary>
    [JsonPropertyName("href")]
    public string Href { get; init; } = string.Empty;

    /// <summary>Link relation type.</summary>
    [JsonPropertyName("rel")]
    public string? Rel { get; init; }

    /// <summary>Query-type variables advertised by the server.</summary>
    [JsonPropertyName("variables")]
    public EdrQueryVariables? Variables { get; init; }
}

/// <summary>Variables describing an EDR data query.</summary>
public sealed record EdrQueryVariables
{
    /// <summary>EDR query type (e.g. <c>position</c> or <c>cube</c>).</summary>
    [JsonPropertyName("query_type")]
    public string? QueryType { get; init; }

    /// <summary>Supported output formats for this query.</summary>
    [JsonPropertyName("output_formats")]
    public IReadOnlyList<string> OutputFormats { get; init; } = [];
}

/// <summary>EDR parameter descriptor.</summary>
public sealed record EdrParameter
{
    /// <summary>Object type (typically <c>Parameter</c>).</summary>
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    /// <summary>Localized parameter description map.</summary>
    [JsonPropertyName("description")]
    public IReadOnlyDictionary<string, string>? Description { get; init; }

    /// <summary>Measurement unit metadata.</summary>
    [JsonPropertyName("unit")]
    public EdrUnit? Unit { get; init; }

    /// <summary>Observed property metadata.</summary>
    [JsonPropertyName("observedProperty")]
    public EdrObservedProperty? ObservedProperty { get; init; }
}

/// <summary>Unit of measurement for an EDR parameter.</summary>
public sealed record EdrUnit
{
    /// <summary>Localized unit label map (e.g. <c>{"en":"Celsius"}</c>).</summary>
    [JsonPropertyName("label")]
    public IReadOnlyDictionary<string, string>? Label { get; init; }

    /// <summary>Optional unit symbol.</summary>
    [JsonPropertyName("symbol")]
    public string? Symbol { get; init; }
}

/// <summary>Observed property descriptor for an EDR parameter.</summary>
public sealed record EdrObservedProperty
{
    /// <summary>Optional identifier URI.</summary>
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    /// <summary>Localized observed property label map (e.g. <c>{"en":"Air temperature"}</c>).</summary>
    [JsonPropertyName("label")]
    public IReadOnlyDictionary<string, string>? Label { get; init; }
}

/// <summary>Query options for an OGC API - EDR position query.</summary>
public sealed record EdrPositionRequest
{
    /// <summary>WKT point or multipoint coordinates (e.g. <c>POINT(-157.8 21.3)</c>).</summary>
    public required string Coords { get; init; }

    /// <summary>Optional ISO-8601 instant or interval filter.</summary>
    public string? DateTime { get; init; }

    /// <summary>Optional parameter names to retrieve.</summary>
    public IReadOnlyList<string>? ParameterNames { get; init; }

    /// <summary>Optional output format (defaults server-side to <c>CoverageJSON</c>).</summary>
    public string? Format { get; init; }

    /// <summary>Optional CRS identifier (defaults server-side to <c>CRS84</c>).</summary>
    public string? Crs { get; init; }
}

/// <summary>Query options for an OGC API - EDR cube query.</summary>
public sealed record EdrCubeRequest
{
    /// <summary>Bounding box as <c>minLon,minLat,maxLon,maxLat</c>.</summary>
    public required string Bbox { get; init; }

    /// <summary>Optional ISO-8601 instant or interval filter.</summary>
    public string? DateTime { get; init; }

    /// <summary>Optional parameter names to retrieve.</summary>
    public IReadOnlyList<string>? ParameterNames { get; init; }

    /// <summary>Optional horizontal resolution override (<c>resolution-x</c>).</summary>
    public int? ResolutionX { get; init; }

    /// <summary>Optional output format (defaults server-side to <c>CoverageJSON</c>).</summary>
    public string? Format { get; init; }

    /// <summary>Optional CRS identifier (defaults server-side to <c>CRS84</c>).</summary>
    public string? Crs { get; init; }
}

/// <summary>CoverageJSON document returned by EDR position or cube queries.</summary>
public sealed record EdrCoverageResponse
{
    /// <summary>CoverageJSON object type (<c>Coverage</c> or <c>CoverageCollection</c>).</summary>
    public string Type { get; init; } = string.Empty;

    /// <summary>Raw parsed CoverageJSON root element.</summary>
    public JsonElement Raw { get; init; }
}
