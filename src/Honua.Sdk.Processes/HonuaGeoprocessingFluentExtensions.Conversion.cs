// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

public static partial class HonuaGeoprocessingFluentExtensions
{
    internal const string PolygonizeProcessId = "conversion.polygonize";
    internal const string RasterizeProcessId = "conversion.rasterize";
    internal const string RasterFormatProcessId = "conversion.raster-format";
    internal const string RasterReprojectConversionProcessId = "conversion.raster-reproject";
    internal const string ImageryClassifyProcessId = "imagery.classify";

    private static readonly string[] AllowedRasterFormats = ["GTiff", "PNG", "JPEG", "COG"];
    private static readonly string[] AllowedImageryTasks = ["classification", "segmentation", "detection"];

    /// <summary>Vectorizes a raster band into polygons via <c>conversion.polygonize</c>.</summary>
    public static async Task<HonuaProcessResults> PolygonizeAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaPolygonizeOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);

        var resolved = options ?? new HonuaPolygonizeOptions();
        var inputs = BuildPolygonizeInputs(source, resolved);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(PolygonizeProcessId, inputs, resolved.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Rasterizes vector features into a GeoTIFF raster via <c>conversion.rasterize</c>.</summary>
    public static async Task<HonuaProcessResults> RasterizeAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference source,
        HonuaRasterizeOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = BuildRasterizeInputs(source, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(RasterizeProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Converts a raster into another file format via <c>conversion.raster-format</c>.</summary>
    public static async Task<HonuaProcessResults> ConvertRasterFormatAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaRasterFormatOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal)
        {
            ["targetFormat"] = HonuaLayerDestination.SerializeString(
                CanonicalizeToken(options.TargetFormat, AllowedRasterFormats, "raster format", nameof(options))),
        };
        if (!string.IsNullOrWhiteSpace(options.Compression))
        {
            inputs["compression"] = HonuaLayerDestination.SerializeString(options.Compression.Trim());
        }

        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(RasterFormatProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Reprojects a raster via <c>conversion.raster-reproject</c>.</summary>
    public static async Task<HonuaProcessResults> ConvertRasterReprojectAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaReprojectRasterOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = BuildReprojectRasterInputs(source, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(RasterReprojectConversionProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Runs delegated imagery inference on a raster via <c>imagery.classify</c>.</summary>
    public static async Task<HonuaProcessResults> ClassifyImageryAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaImageryClassifyOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);

        var resolved = options ?? new HonuaImageryClassifyOptions();
        var inputs = BuildImageryClassifyInputs(source, resolved);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(ImageryClassifyProcessId, inputs, resolved.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    private static Dictionary<string, JsonElement> BuildPolygonizeInputs(HonuaRasterReference source, HonuaPolygonizeOptions options)
    {
        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal);
        if (options.Band is { } band)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(band, nameof(options));
            inputs["band"] = HonuaLayerDestination.SerializeString(band.ToString(CultureInfo.InvariantCulture));
        }

        if (options.Connectedness is { } connectedness)
        {
            if (connectedness is not (4 or 8))
            {
                throw new ArgumentOutOfRangeException(nameof(options), connectedness, "Connectedness must be 4 or 8.");
            }

            inputs["connectedness"] = HonuaLayerDestination.SerializeString(connectedness.ToString(CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrWhiteSpace(options.FieldName))
        {
            inputs["fieldName"] = HonuaLayerDestination.SerializeString(options.FieldName.Trim());
        }

        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildRasterizeInputs(HonuaLayerReference source, HonuaRasterizeOptions options)
    {
        var hasBurn = options.BurnValue.HasValue;
        var hasAttr = !string.IsNullOrWhiteSpace(options.Attribute);
        if (hasBurn == hasAttr)
        {
            throw new ArgumentException("Rasterize requires exactly one of BurnValue or Attribute.", nameof(options));
        }

        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["source"] = EncodeInlineGeoJsonBase64(source, nameof(source)),
        };
        if (options.BurnValue is { } burn)
        {
            inputs["burnValue"] = HonuaLayerDestination.SerializeString(FormatFiniteNumber(burn, nameof(options)));
        }
        else
        {
            inputs["attribute"] = HonuaLayerDestination.SerializeString(options.Attribute!.Trim());
        }

        if (options.CellSize is { } cellSize)
        {
            inputs["cellSize"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(cellSize, nameof(options)));
        }

        AddOptionalDimensions(inputs, options.Width, options.Height, nameof(options));
        if (options.NoData is { } noData)
        {
            inputs["nodata"] = HonuaLayerDestination.SerializeString(FormatFiniteNumber(noData, nameof(options)));
        }

        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildImageryClassifyInputs(HonuaRasterReference source, HonuaImageryClassifyOptions options)
    {
        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(options.Model))
        {
            inputs["model"] = HonuaLayerDestination.SerializeString(options.Model.Trim());
        }

        if (!string.IsNullOrWhiteSpace(options.Task))
        {
            inputs["task"] = HonuaLayerDestination.SerializeString(
                CanonicalizeToken(options.Task, AllowedImageryTasks, "imagery task", nameof(options)));
        }

        if (options.ConfidenceThreshold is { } threshold)
        {
            if (!double.IsFinite(threshold) || threshold is < 0d or > 1d)
            {
                throw new ArgumentOutOfRangeException(nameof(options), threshold, "ConfidenceThreshold must be between 0 and 1.");
            }

            inputs["confidenceThreshold"] = HonuaLayerDestination.SerializeString(threshold.ToString(CultureInfo.InvariantCulture));
        }

        return inputs;
    }
}
