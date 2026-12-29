// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

public static partial class HonuaGeoprocessingFluentExtensions
{
    internal const string AspectProcessId = "surface.aspect";
    internal const string HillshadeProcessId = "surface.hillshade";
    internal const string RasterStatisticsProcessId = "raster.statistics";
    internal const string RasterHistogramProcessId = "raster.histogram";
    internal const string MosaicProcessId = "raster.mosaic";
    internal const string ResampleProcessId = "raster.resample";

    private static readonly string[] AllowedResamplingMethods = ["nearestneighbor", "bilinear", "cubic", "lanczos"];

    /// <summary>Computes a compass-bearing terrain aspect raster from an elevation DEM via <c>surface.aspect</c>.</summary>
    public static async Task<HonuaProcessResults> AspectAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaAspectOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);

        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(AspectProcessId, inputs, options?.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Computes a terrain hillshade raster from an elevation DEM via <c>surface.hillshade</c>.</summary>
    public static async Task<HonuaProcessResults> HillshadeAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaHillshadeOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);

        var resolved = options ?? new HonuaHillshadeOptions();
        var inputs = BuildHillshadeInputs(source, resolved);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(HillshadeProcessId, inputs, resolved.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Computes per-band raster summary statistics via <c>raster.statistics</c>.</summary>
    public static async Task<HonuaProcessResults> RasterStatisticsAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaRasterBandsOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);

        var resolved = options ?? new HonuaRasterBandsOptions();
        var inputs = BuildRasterBandsInputs(source, resolved);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(RasterStatisticsProcessId, inputs, resolved.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Computes per-band 256-bin raster histograms via <c>raster.histogram</c>.</summary>
    public static async Task<HonuaProcessResults> RasterHistogramAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaRasterBandsOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);

        var resolved = options ?? new HonuaRasterBandsOptions();
        var inputs = BuildRasterBandsInputs(source, resolved);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(RasterHistogramProcessId, inputs, resolved.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Combines two or more inline GeoTIFF rasters into a single raster via <c>raster.mosaic</c>.</summary>
    public static async Task<HonuaProcessResults> MosaicAsync(
        this IHonuaProcessesClient client,
        HonuaMosaicRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(request);

        var inputs = BuildMosaicInputs(request);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(MosaicProcessId, inputs, request.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Resamples a raster to the requested cell size and resampling algorithm via <c>raster.resample</c>.</summary>
    public static async Task<HonuaProcessResults> ResampleAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaResampleOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = BuildResampleInputs(source, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(ResampleProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    private static Dictionary<string, JsonElement> BuildHillshadeInputs(
        HonuaRasterReference source,
        HonuaHillshadeOptions options)
    {
        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal);
        if (options.Azimuth is { } azimuth)
        {
            if (!double.IsFinite(azimuth) || azimuth is < 0d or > 360d)
            {
                throw new ArgumentOutOfRangeException(nameof(options), azimuth, "Hillshade azimuth must be between 0 and 360 degrees.");
            }

            inputs["azimuth"] = HonuaLayerDestination.SerializeString(FormatFiniteNumber(azimuth, nameof(options.Azimuth)));
        }

        if (options.Altitude is { } altitude)
        {
            if (!double.IsFinite(altitude) || altitude is < 0d or > 90d)
            {
                throw new ArgumentOutOfRangeException(nameof(options), altitude, "Hillshade altitude must be between 0 and 90 degrees.");
            }

            inputs["altitude"] = HonuaLayerDestination.SerializeString(FormatFiniteNumber(altitude, nameof(options.Altitude)));
        }

        if (options.ZFactor is { } zFactor)
        {
            inputs["zFactor"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(zFactor, nameof(options.ZFactor)));
        }

        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildRasterBandsInputs(
        HonuaRasterReference source,
        HonuaRasterBandsOptions options)
    {
        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal);
        if (options.Bands is { Count: > 0 } bands)
        {
            foreach (var band in bands)
            {
                ArgumentOutOfRangeException.ThrowIfLessThan(band, 1, nameof(options));
            }

            inputs["bands"] = HonuaLayerDestination.SerializeString(
                string.Join(',', bands.Select(band => band.ToString(CultureInfo.InvariantCulture))));
        }

        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildMosaicInputs(HonuaMosaicRequest request)
    {
        ArgumentNullException.ThrowIfNull(request.Sources);
        if (request.Sources.Count < 2)
        {
            throw new ArgumentException("Mosaic requires at least two source rasters.", nameof(request));
        }

        var encoded = new string[request.Sources.Count];
        for (var i = 0; i < request.Sources.Count; i++)
        {
            ArgumentNullException.ThrowIfNull(request.Sources[i]);
            encoded[i] = request.Sources[i].ToInlineBase64(MosaicProcessId);
        }

        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["sources"] = HonuaLayerDestination.SerializeString(string.Join('|', encoded)),
        };

        if (!string.IsNullOrWhiteSpace(request.Operator))
        {
            var op = request.Operator.Trim();
            var canonical = op.Equals("first", StringComparison.OrdinalIgnoreCase) ? "first"
                : op.Equals("last", StringComparison.OrdinalIgnoreCase) ? "last"
                : throw new ArgumentException($"Unsupported mosaic operator '{request.Operator}'. Allowed: first, last.", nameof(request));
            inputs["operator"] = HonuaLayerDestination.SerializeString(canonical);
        }

        AddResamplingInput(inputs, request.Resampling, nameof(request));
        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildResampleInputs(
        HonuaRasterReference source,
        HonuaResampleOptions options)
    {
        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal)
        {
            ["cellSize"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(options.CellSize, nameof(options.CellSize))),
        };

        if (options.CellSizeY is { } cellSizeY)
        {
            inputs["cellSizeY"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(cellSizeY, nameof(options.CellSizeY)));
        }

        AddResamplingInput(inputs, options.Resampling, nameof(options));
        return inputs;
    }

    private static void AddResamplingInput(Dictionary<string, JsonElement> inputs, string? resampling, string paramName)
    {
        if (string.IsNullOrWhiteSpace(resampling))
        {
            return;
        }

        var trimmed = resampling.Trim();
        var canonical = AllowedResamplingMethods.FirstOrDefault(
            method => method.Equals(trimmed, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException(
                $"Unsupported resampling method '{resampling}'. Allowed: {string.Join(", ", AllowedResamplingMethods)}.",
                paramName);

        inputs["resampling"] = HonuaLayerDestination.SerializeString(canonical);
    }
}
