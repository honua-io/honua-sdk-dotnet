// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;

namespace Honua.Sdk.OgcFeatures.Maps.Models;

/// <summary>Hypermedia link entry in an OGC API Maps document.</summary>
public sealed record OgcMapsLink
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

    /// <summary>Human-readable title of the link.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }
}

/// <summary>Landing page metadata returned by an OGC API Maps root endpoint.</summary>
public sealed record OgcMapsLandingPage
{
    /// <summary>Service title.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    /// <summary>Service description.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Hypermedia links exposed by the OGC API Maps service.</summary>
    [JsonPropertyName("links")]
    public IReadOnlyList<OgcMapsLink> Links { get; init; } = [];
}

/// <summary>Conformance class declaration returned by an OGC API Maps endpoint.</summary>
public sealed record OgcMapsConformance
{
    /// <summary>Conformance class URIs implemented by the server.</summary>
    [JsonPropertyName("conformsTo")]
    public IReadOnlyList<string> ConformsTo { get; init; } = [];
}

/// <summary>Parameters for rendering a dataset-level or collection-level OGC API Maps image.</summary>
public sealed record OgcMapRequest
{
    /// <summary>Bounding box formatted as <c>minX,minY,maxX,maxY</c>.</summary>
    public string? Bbox { get; init; }

    /// <summary>Coordinate reference system URI for <see cref="Bbox"/> (<c>bbox-crs</c>).</summary>
    public string? BboxCrs { get; init; }

    /// <summary>Output coordinate reference system URI (<c>crs</c>).</summary>
    public string? Crs { get; init; }

    /// <summary>Output image width in pixels.</summary>
    public int? Width { get; init; }

    /// <summary>Output image height in pixels.</summary>
    public int? Height { get; init; }

    /// <summary>Whether the rendered map background should be transparent.</summary>
    public bool? Transparent { get; init; }

    /// <summary>Desired image format as a short token (<c>png</c>, <c>jpeg</c>, <c>tiff</c>) or media type.</summary>
    public string? Format { get; init; }

    /// <summary>Collection identifiers to include in a dataset-level map render.</summary>
    public IReadOnlyList<string>? Collections { get; init; }

    /// <summary>Temporal instant or interval filter (<c>datetime</c>).</summary>
    public string? DateTime { get; init; }

    /// <summary>Optional style identifier for styled map rendering (<c>/styles/{styleId}/map</c>).</summary>
    public string? StyleId { get; init; }

    /// <summary>Additional extension query parameters appended verbatim.</summary>
    public IReadOnlyDictionary<string, string>? ExtraParameters { get; init; }
}

/// <summary>Rendered map image returned by an OGC API Maps endpoint.</summary>
public sealed record OgcMapImage
{
    /// <summary>Encoded image payload bytes.</summary>
    [SuppressMessage("Performance", "CA1819:Properties should not return arrays", Justification = "Matches WmsMapImage and WmtsTileImage binary payload contract.")]
    public byte[] Data { get; init; } = [];

    /// <summary>Media type reported by the server (for example <c>image/png</c>).</summary>
    public string ContentType { get; init; } = "image/png";

    /// <summary>Requested image width in pixels, when specified.</summary>
    public int? Width { get; init; }

    /// <summary>Requested image height in pixels, when specified.</summary>
    public int? Height { get; init; }
}
