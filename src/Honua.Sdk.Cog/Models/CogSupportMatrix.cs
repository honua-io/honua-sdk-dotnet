// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;

namespace Honua.Sdk.Cog.Models;

/// <summary>Supported raster output formats evaluated by the Honua COG support matrix.</summary>
public enum CogTileOutputFormat
{
    /// <summary>Portable Network Graphics tile output.</summary>
    Png = 0,

    /// <summary>JPEG tile output.</summary>
    Jpeg = 1,

    /// <summary>WebP tile output.</summary>
    WebP = 2,

    /// <summary>GeoTIFF tile output.</summary>
    Tiff = 3,

    /// <summary>Cloud-Optimized GeoTIFF output.</summary>
    Cog = 4,

    /// <summary>Raw sample payload output.</summary>
    Raw = 5
}

/// <summary>Support-matrix disposition classifying direct COG serving compatibility.</summary>
public enum CogSupportDisposition
{
    /// <summary>Supported for direct managed COG tile serving.</summary>
    DirectServe = 0,

    /// <summary>Source CRS is not EPSG:3857 and requires durable GDAL reprojection.</summary>
    UnsupportedCrs = 1,

    /// <summary>Requested tile matrix set is outside the supported Web Mercator gridsets.</summary>
    UnsupportedTileMatrixSet = 2,

    /// <summary>Source TIFF compression is not directly supported.</summary>
    UnsupportedCompression = 3,

    /// <summary>Source TIFF predictor is not directly supported.</summary>
    UnsupportedPredictor = 4,

    /// <summary>Source GeoTIFF is not internally tiled.</summary>
    UntiledSource = 5,

    /// <summary>Source sample or planar layout is not directly supported.</summary>
    UnsupportedSampleLayout = 6,

    /// <summary>Requested output format cannot be directly served from this source.</summary>
    UnsupportedOutputFormat = 7,

    /// <summary>Source grid is misaligned with the requested tile matrix.</summary>
    MisalignedGrid = 8
}

/// <summary>Structured guidance for promoting an unsupported or over-budget raster request to OGC Processes.</summary>
public sealed record CogPromotionHint
{
    /// <summary>Target OGC Processes identifier for durable execution, such as <c>raster.resample</c>.</summary>
    public required string ProcessId { get; init; }

    /// <summary>Executable OGC Processes submission route.</summary>
    [SuppressMessage(
        "Design",
        "CA1056:URI-like properties should not be strings",
        Justification = "Mirrors the server JSON wire contract which carries relative execution paths as strings.")]
    public required string SubmitUrl { get; init; }

    /// <summary>Actionable promotion guidance returned by Honua Server or the SDK.</summary>
    public required string Guidance { get; init; }

    /// <summary>Builds the canonical Honua OGC Processes execution route for a process identifier.</summary>
    [SuppressMessage(
        "Design",
        "CA1055:URI-like return values should not be strings",
        Justification = "Mirrors the server JSON wire contract which carries relative execution paths as strings.")]
    public static string BuildExecutionUrl(string processId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(processId);
        return $"/ogc/processes/processes/{Uri.EscapeDataString(processId)}/execution";
    }
}

/// <summary>Result of evaluating a COG or tile matrix set against Honua's managed support matrix.</summary>
public sealed record CogSupportEvaluation
{
    /// <summary>Indicates whether the source or tile matrix set is supported for direct managed serving.</summary>
    public required bool IsSupported { get; init; }

    /// <summary>Normalized support-matrix disposition.</summary>
    public required CogSupportDisposition Disposition { get; init; }

    /// <summary>Stable machine-readable support code.</summary>
    public required string Code { get; init; }

    /// <summary>Human-readable explanation of the evaluation result.</summary>
    public required string Reason { get; init; }

    /// <summary>Recommended asynchronous promotion process identifier when unsupported.</summary>
    public string? PromotionProcessId { get; init; }
}

/// <summary>Client-side support-matrix rules matching Honua Server's managed COG direct-serve contract.</summary>
public static class CogSupportMatrix
{
    /// <summary>Default OGC Processes identifier recommended when a COG cannot be directly served.</summary>
    public const string DefaultPromotionProcessId = "raster.resample";

    private const int WebMercatorSrid = 3857;
    private const int ChunkyPlanarConfig = 1;

    /// <summary>Tile matrix sets directly supported on managed COG tile routes.</summary>
    public static IReadOnlyList<string> SupportedTileMatrixSets { get; } =
        ["WebMercatorQuad", "GoogleMapsCompatible"];

    /// <summary>TIFF compressions directly supported by Honua Server managed COG serving.</summary>
    public static IReadOnlyList<string> SupportedCompressions { get; } =
        ["NONE", "DEFLATE", "LZW", "ZSTD", "JPEG"];

    /// <summary>TIFF predictors directly supported by Honua Server managed COG serving.</summary>
    public static IReadOnlyList<int> SupportedPredictors { get; } = [1, 2];

    /// <summary>Public HTTP tile format extensions accepted by the standalone COG tile route.</summary>
    public static IReadOnlyList<string> SupportedPublicTileFormats { get; } =
        ["png", "jpg", "jpeg", "webp"];

    /// <summary>Returns whether a tile matrix set identifier is directly supported for managed COG serving.</summary>
    public static bool IsSupportedTileMatrixSet(string? tileMatrixSetId)
    {
        if (string.IsNullOrWhiteSpace(tileMatrixSetId))
        {
            return false;
        }

        var trimmed = tileMatrixSetId.Trim();
        return string.Equals(trimmed, "WebMercatorQuad", StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, "GoogleMapsCompatible", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Evaluates whether a tile matrix set is directly supported for managed COG serving.</summary>
    public static CogSupportEvaluation EvaluateTileMatrixSet(string? tileMatrixSetId)
    {
        if (IsSupportedTileMatrixSet(tileMatrixSetId))
        {
            return Supported();
        }

        return Unsupported(
            CogSupportDisposition.UnsupportedTileMatrixSet,
            "COG_UNSUPPORTED_TMS",
            $"Tile matrix set '{tileMatrixSetId}' is not directly supported for managed COG serving. Supported gridsets: WebMercatorQuad, GoogleMapsCompatible.");
    }

    /// <summary>Evaluates parsed COG metadata and target format against Honua's managed support matrix.</summary>
    public static CogSupportEvaluation Evaluate(
        CogMetadata metadata,
        CogTileOutputFormat format = CogTileOutputFormat.Png)
    {
        ArgumentNullException.ThrowIfNull(metadata);

        return EvaluateContainer(metadata)
            ?? EvaluateCodecAndLayout(metadata)
            ?? EvaluateFormatCompatibility(metadata, format);
    }

    private static CogSupportEvaluation? EvaluateContainer(CogMetadata metadata)
    {
        if (metadata.TileWidth <= 0 || metadata.TileHeight <= 0 || metadata.Overviews.Count == 0)
        {
            return Unsupported(
                CogSupportDisposition.UntiledSource,
                "COG_UNTILED_SOURCE",
                "Managed COG tile serving requires an internally tiled GeoTIFF with at least one IFD.");
        }

        if (metadata.Srid != WebMercatorSrid)
        {
            var found = metadata.Srid is { } srid ? $"EPSG:{srid}" : metadata.HasCustomCrs ? "a custom CRS" : "no CRS";
            return Unsupported(
                CogSupportDisposition.UnsupportedCrs,
                "COG_UNSUPPORTED_CRS",
                $"Managed COG direct tile serving requires EPSG:3857 (found {found}). Reproject via durable GDAL geoprocessing.");
        }

        return null;
    }

    private static CogSupportEvaluation? EvaluateCodecAndLayout(CogMetadata metadata)
    {
        if (!SupportedCompressions.Contains(metadata.Compression, StringComparer.OrdinalIgnoreCase))
        {
            return Unsupported(
                CogSupportDisposition.UnsupportedCompression,
                "COG_UNSUPPORTED_COMPRESSION",
                $"Compression '{metadata.Compression}' is not supported for managed COG tile serving.");
        }

        if (metadata.Predictor is not (0 or 1 or 2))
        {
            return Unsupported(
                CogSupportDisposition.UnsupportedPredictor,
                "COG_UNSUPPORTED_PREDICTOR",
                $"TIFF predictor {metadata.Predictor} is not supported for managed COG tile serving. Prepare sources with predictor 1 or 2.");
        }

        if (metadata.PlanarConfiguration != ChunkyPlanarConfig)
        {
            return Unsupported(
                CogSupportDisposition.UnsupportedSampleLayout,
                "COG_UNSUPPORTED_PLANAR_LAYOUT",
                $"PlanarConfiguration {metadata.PlanarConfiguration} is not supported for managed COG tile serving. Only chunky (1) tiles are directly served.");
        }

        return null;
    }

    private static CogSupportEvaluation EvaluateFormatCompatibility(
        CogMetadata metadata,
        CogTileOutputFormat format)
    {
        if (string.Equals(metadata.Compression, "JPEG", StringComparison.OrdinalIgnoreCase))
        {
            return EvaluateJpegCompatibility(metadata, format);
        }

        if (format is CogTileOutputFormat.Tiff or CogTileOutputFormat.Cog or CogTileOutputFormat.Raw)
        {
            return Supported();
        }

        var canEncodeDisplay = metadata.PixelType is "uint8" or "uint16"
            && metadata.BandCount is 1 or 3 or 4
            && metadata.PhotometricInterpretation is 0 or 1 or 2;
        if (canEncodeDisplay)
        {
            return Supported();
        }

        return Unsupported(
            CogSupportDisposition.UnsupportedOutputFormat,
            "COG_UNSUPPORTED_OUTPUT_FORMAT",
            $"Pixel layout ({metadata.PixelType}, {metadata.BandCount} band(s), photometric {metadata.PhotometricInterpretation}) cannot be directly encoded as {format}. Request GeoTIFF or promote to durable GDAL rendering.");
    }

    private static CogSupportEvaluation EvaluateJpegCompatibility(
        CogMetadata metadata,
        CogTileOutputFormat format)
    {
        var isGrayscale = metadata.BandCount == 1 && metadata.PhotometricInterpretation is 0 or 1;
        var isColor = metadata.BandCount == 3 && metadata.PhotometricInterpretation is 2 or 6;
        if (metadata.BitsPerSample != 8 || (!isGrayscale && !isColor))
        {
            return Unsupported(
                CogSupportDisposition.UnsupportedSampleLayout,
                "COG_UNSUPPORTED_JPEG_LAYOUT",
                "Managed JPEG COG serving supports 8-bit chunky grayscale, RGB, and YCbCr tiles only.");
        }

        if (format != CogTileOutputFormat.Jpeg)
        {
            return Unsupported(
                CogSupportDisposition.UnsupportedOutputFormat,
                "COG_JPEG_TRANSCODE_UNSUPPORTED",
                "JPEG-compressed COGs are served directly as jpg without transcoding. Request .jpg or promote to durable GDAL rendering.");
        }

        return Supported();
    }

    private static CogSupportEvaluation Supported() => new()
    {
        IsSupported = true,
        Disposition = CogSupportDisposition.DirectServe,
        Code = "COG_DIRECT_SERVE",
        Reason = "Supported for direct managed COG tile serving.",
    };

    private static CogSupportEvaluation Unsupported(
        CogSupportDisposition disposition,
        string code,
        string reason) => new()
        {
            IsSupported = false,
            Disposition = disposition,
            Code = code,
            Reason = reason,
            PromotionProcessId = DefaultPromotionProcessId,
        };
}
