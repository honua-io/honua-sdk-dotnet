// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.GeoServices.Printing;

/// <summary>Output file formats supported by the Honua PrintingTools GPServer service.</summary>
public enum PrintOutputFormat
{
    /// <summary>32-bit Portable Network Graphics (<c>PNG32</c>).</summary>
    Png32,

    /// <summary>Portable Document Format (<c>PDF</c>, requires Pro edition).</summary>
    Pdf,

    /// <summary>JPEG image (<c>JPG</c>).</summary>
    Jpg,
}

/// <summary>Well-known layout template names exposed by Honua PrintingTools.</summary>
public static class PrintLayoutTemplates
{
    /// <summary>Map-only layout without page chrome (available on all editions).</summary>
    public const string MapOnly = "MAP_ONLY";

    /// <summary>US Letter portrait layout (requires Pro edition).</summary>
    public const string LetterAnsiAPortrait = "Letter ANSI A Portrait";

    /// <summary>US Letter landscape layout (requires Pro edition).</summary>
    public const string LetterAnsiALandscape = "Letter ANSI A Landscape";

    /// <summary>ISO A4 portrait layout (requires Pro edition).</summary>
    public const string A4Portrait = "A4 Portrait";

    /// <summary>ISO A4 landscape layout (requires Pro edition).</summary>
    public const string A4Landscape = "A4 Landscape";

    /// <summary>ISO A3 portrait layout (requires Pro edition).</summary>
    public const string A3Portrait = "A3 Portrait";

    /// <summary>ISO A3 landscape layout (requires Pro edition).</summary>
    public const string A3Landscape = "A3 Landscape";
}

/// <summary>Standard GPServer print job status strings returned by Honua PrintingTools.</summary>
public static class PrintJobStatuses
{
    /// <summary>Job has been queued for background rendering.</summary>
    public const string Submitted = "esriJobSubmitted";

    /// <summary>Job is actively rendering.</summary>
    public const string Executing = "esriJobExecuting";

    /// <summary>Job completed successfully and its output file is ready.</summary>
    public const string Succeeded = "esriJobSucceeded";

    /// <summary>Job failed during rendering.</summary>
    public const string Failed = "esriJobFailed";

    /// <summary>Job was cancelled before completion.</summary>
    public const string Cancelled = "esriJobCancelled";

    /// <summary>The server stopped the job because it ran too long.</summary>
    public const string TimedOut = "esriJobTimedOut";
}

/// <summary>Typed map export specification serialized into the <c>Web_Map_as_JSON</c> GP parameter.</summary>
public sealed record PrintMapDefinition
{
    /// <summary>Map extent, scale, and spatial reference options.</summary>
    [JsonPropertyName("mapOptions")]
    public PrintMapOptions? MapOptions { get; init; }

    /// <summary>Operational layers to render in order.</summary>
    [JsonPropertyName("operationalLayers")]
    public IReadOnlyList<PrintOperationalLayer>? OperationalLayers { get; init; }

    /// <summary>Output resolution and pixel dimension options.</summary>
    [JsonPropertyName("exportOptions")]
    public PrintExportOptions? ExportOptions { get; init; }

    /// <summary>Layout title, author, copyright, and legend visibility options.</summary>
    [JsonPropertyName("layoutOptions")]
    public PrintLayoutOptions? LayoutOptions { get; init; }

    /// <summary>Optional raw basemap JSON object forwarded verbatim to the server.</summary>
    [JsonPropertyName("baseMap")]
    public JsonElement? BaseMap { get; init; }
}

/// <summary>Map viewport extent, optional scale, and spatial reference for a print export.</summary>
public sealed record PrintMapOptions
{
    /// <summary>Bounding extent to render.</summary>
    [JsonPropertyName("extent")]
    public PrintMapExtent? Extent { get; init; }

    /// <summary>Optional target map scale denominator.</summary>
    [JsonPropertyName("scale")]
    public double? Scale { get; init; }

    /// <summary>Optional map-level spatial reference fallback.</summary>
    [JsonPropertyName("spatialReference")]
    public PrintSpatialReference? SpatialReference { get; init; }
}

/// <summary>Rectangular map extent in the coordinate system identified by <see cref="SpatialReference"/>.</summary>
public sealed record PrintMapExtent
{
    /// <summary>Minimum X coordinate.</summary>
    [JsonPropertyName("xmin")]
    public double Xmin { get; init; }

    /// <summary>Minimum Y coordinate.</summary>
    [JsonPropertyName("ymin")]
    public double Ymin { get; init; }

    /// <summary>Maximum X coordinate.</summary>
    [JsonPropertyName("xmax")]
    public double Xmax { get; init; }

    /// <summary>Maximum Y coordinate.</summary>
    [JsonPropertyName("ymax")]
    public double Ymax { get; init; }

    /// <summary>Optional spatial reference for the extent coordinates.</summary>
    [JsonPropertyName("spatialReference")]
    public PrintSpatialReference? SpatialReference { get; init; }
}

/// <summary>Spatial reference identified by well-known ID or WKT.</summary>
public sealed record PrintSpatialReference
{
    /// <summary>Well-known spatial reference identifier (for example <c>4326</c> or <c>3857</c>).</summary>
    [JsonPropertyName("wkid")]
    public int? Wkid { get; init; }

    /// <summary>Latest well-known spatial reference identifier.</summary>
    [JsonPropertyName("latestWkid")]
    public int? LatestWkid { get; init; }

    /// <summary>Optional well-known text definition.</summary>
    [JsonPropertyName("wkt")]
    public string? Wkt { get; init; }
}

/// <summary>Operational layer entry referencing a Honua MapServer or FeatureServer service or layer.</summary>
public sealed record PrintOperationalLayer
{
    /// <summary>Optional client-assigned layer identifier.</summary>
    [JsonPropertyName("id")]
    public string? Id { get; init; }

    /// <summary>Optional display title used in layout legends.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    /// <summary>Service or layer URL (for example <c>.../rest/services/{serviceId}/MapServer/{layerId}</c>).</summary>
    [JsonPropertyName("url")]
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "Mirrors the PrintingTools JSON wire contract.")]
    public string? Url { get; init; }

    /// <summary>Optional layer opacity in the range <c>0.0</c> to <c>1.0</c>.</summary>
    [JsonPropertyName("opacity")]
    public double? Opacity { get; init; }

    /// <summary>Optional visibility flag; defaults to visible when omitted.</summary>
    [JsonPropertyName("visibility")]
    public bool? Visibility { get; init; }
}

/// <summary>Resolution and output size options for a print export.</summary>
public sealed record PrintExportOptions
{
    /// <summary>Optional dots per inch (clamped to <c>72..600</c>; server defaults to <c>96</c>).</summary>
    [JsonPropertyName("dpi")]
    public int? Dpi { get; init; }

    /// <summary>Pixel dimensions <c>[width, height]</c> or <c>[width]</c>; required when using <c>MAP_ONLY</c>.</summary>
    [JsonPropertyName("outputSize")]
    public IReadOnlyList<int>? OutputSize { get; init; }
}

/// <summary>Layout element text and legend configuration for a print export.</summary>
public sealed record PrintLayoutOptions
{
    /// <summary>Optional title text rendered in the layout header.</summary>
    [JsonPropertyName("titleText")]
    public string? TitleText { get; init; }

    /// <summary>Optional author attribution text.</summary>
    [JsonPropertyName("authorText")]
    public string? AuthorText { get; init; }

    /// <summary>Optional copyright or data attribution text.</summary>
    [JsonPropertyName("copyrightText")]
    public string? CopyrightText { get; init; }

    /// <summary>Optional flag controlling whether the layout legend is rendered.</summary>
    [JsonPropertyName("showLegend")]
    public bool? ShowLegend { get; init; }
}

/// <summary>Request payload for synchronous or asynchronous map export via PrintingTools.</summary>
public sealed record PrintMapRequest
{
    /// <summary>Typed map specification serialized into <c>Web_Map_as_JSON</c> (mutually exclusive with <see cref="RawMapJson"/>).</summary>
    public PrintMapDefinition? Map { get; init; }

    /// <summary>Raw JSON payload forwarded verbatim as <c>Web_Map_as_JSON</c> (mutually exclusive with <see cref="Map"/>).</summary>
    public string? RawMapJson { get; init; }

    /// <summary>Optional output format (defaults to <see cref="PrintOutputFormat.Png32"/> on the server).</summary>
    public PrintOutputFormat? Format { get; init; }

    /// <summary>Optional layout template name (defaults to <see cref="PrintLayoutTemplates.MapOnly"/> on the server).</summary>
    public string? LayoutTemplate { get; init; }

    /// <summary>Optional per-request output byte cap overriding the client default ceiling.</summary>
    public long? MaxResponseBytes { get; init; }

    /// <summary>Creates a print request targeting the specified map extent and optional output format or layout template.</summary>
    public static PrintMapRequest ForExtent(
        PrintMapExtent extent,
        PrintOutputFormat format = PrintOutputFormat.Png32,
        string? layoutTemplate = null)
    {
        ArgumentNullException.ThrowIfNull(extent);
        return new PrintMapRequest
        {
            Map = new PrintMapDefinition
            {
                MapOptions = new PrintMapOptions
                {
                    Extent = extent,
                    SpatialReference = extent.SpatialReference,
                },
            },
            Format = format,
            LayoutTemplate = layoutTemplate,
        };
    }

    /// <summary>Returns a copy of this request with the specified pixel dimensions and optional DPI.</summary>
    public PrintMapRequest WithSize(int width, int height, int? dpi = null)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(width, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(height, 0);
        var map = Map ?? new PrintMapDefinition();
        return this with
        {
            Map = map with
            {
                ExportOptions = (map.ExportOptions ?? new PrintExportOptions()) with
                {
                    OutputSize = [width, height],
                    Dpi = dpi ?? map.ExportOptions?.Dpi,
                },
            },
        };
    }

    /// <summary>Returns a copy of this request with the specified layout options.</summary>
    public PrintMapRequest WithLayout(PrintLayoutOptions layoutOptions)
    {
        ArgumentNullException.ThrowIfNull(layoutOptions);
        var map = Map ?? new PrintMapDefinition();
        return this with
        {
            Map = map with { LayoutOptions = layoutOptions },
        };
    }

    /// <summary>Returns a copy of this request with additional operational layers appended.</summary>
    public PrintMapRequest WithLayers(params PrintOperationalLayer[] layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        var map = Map ?? new PrintMapDefinition();
        IReadOnlyList<PrintOperationalLayer> merged = map.OperationalLayers is { Count: > 0 } existing
            ? [.. existing, .. layers]
            : [.. layers];
        return this with
        {
            Map = map with { OperationalLayers = merged },
        };
    }
}
