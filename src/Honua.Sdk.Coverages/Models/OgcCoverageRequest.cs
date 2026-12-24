// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.Coverages.Models;

/// <summary>Supported output formats for OGC API Coverages <c>/coverage</c> requests.</summary>
public enum OgcCoverageFormat
{
    /// <summary>GeoTIFF encoding (<c>f=geotiff</c>, <c>image/tiff</c>).</summary>
    GeoTiff = 0,

    /// <summary>PNG encoding (<c>f=png</c>, <c>image/png</c>).</summary>
    Png = 1,
}

/// <summary>Query parameters for <c>GET /ogc/coverages/collections/{collectionId}/coverage</c>.</summary>
public sealed record OgcCoverageRequest
{
    /// <summary>Output format; server defaults to GeoTIFF when omitted.</summary>
    public OgcCoverageFormat? Format { get; init; }

    /// <summary>Optional raw <c>f</c> format value that takes precedence over <see cref="Format"/>.</summary>
    public string? FormatOverride { get; init; }

    /// <summary>Spatial bounding box as 4 (2D) or 6 (3D) coordinates.</summary>
    public IReadOnlyList<double>? Bbox { get; init; }

    /// <summary>CRS identifier for <see cref="Bbox"/> coordinates (<c>bbox-crs</c>).</summary>
    public string? BboxCrs { get; init; }

    /// <summary>Requested output CRS identifier (<c>crs</c>).</summary>
    public string? Crs { get; init; }

    /// <summary>Band names to select (<c>properties</c>).</summary>
    public IReadOnlyList<string>? Properties { get; init; }

    /// <summary>Requested native CRS pixel resolution as 1 or 2 positive values.</summary>
    public IReadOnlyList<double>? Resolution { get; init; }

    /// <summary>Positive multiplier for the native pixel size (<c>scale-factor</c>).</summary>
    public double? ScaleFactor { get; init; }

    /// <summary>Explicit <c>scale-size</c> expression taking precedence over width and height.</summary>
    public string? ScaleSize { get; init; }

    /// <summary>Target output width in pixels when <see cref="ScaleSize"/> is not set.</summary>
    public int? ScaleWidth { get; init; }

    /// <summary>Target output height in pixels when <see cref="ScaleSize"/> is not set.</summary>
    public int? ScaleHeight { get; init; }

    /// <summary>Per-axis scale factor expression (<c>scale-axes</c>).</summary>
    public string? ScaleAxes { get; init; }

    /// <summary>Temporal instant or interval filter (<c>datetime</c>).</summary>
    public string? DateTime { get; init; }

    /// <summary>Named axis trim or slice expressions sent as repeated <c>subset</c> parameters.</summary>
    public IReadOnlyList<string>? Subsets { get; init; }

    /// <summary>Optional query token (<c>token</c>).</summary>
    public string? Token { get; init; }

    /// <summary>Additional query parameters appended verbatim.</summary>
    public IReadOnlyDictionary<string, string?>? AdditionalParameters { get; init; }

    /// <summary>Describes this record without the values of its secrets.</summary>
    public override string ToString()
    {
        var text = new StringBuilder("OgcCoverageRequest { ");
        (this with { Token = HonuaAuthenticationSupport.RedactSecret(Token) }).PrintMembers(text);
        return text.Append(" }").ToString();
    }
}
