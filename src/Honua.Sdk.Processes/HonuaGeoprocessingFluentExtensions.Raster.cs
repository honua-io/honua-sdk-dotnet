// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

public static partial class HonuaGeoprocessingFluentExtensions
{
    internal const string ZonalStatisticsProcessId = "raster.zonal-statistics";
    internal const string MapAlgebraProcessId = "raster.map-algebra";
    internal const string SpectralIndexProcessId = "raster.spectral-index";
    internal const string ViewshedProcessId = "surface.viewshed";
    internal const string SlopeProcessId = "surface.slope";
    internal const string ContourProcessId = "surface.contour";

    private const int MaxMapAlgebraSources = 26;

    /// <summary>Computes zonal aggregates over a raster using polygonal zones via <c>raster.zonal-statistics</c>.</summary>
    public static async Task<HonuaProcessResults> ZonalStatisticsAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaZonalStatisticsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(request);

        var inputs = BuildZonalStatisticsInputs(source, request);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(ZonalStatisticsProcessId, inputs, request.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Evaluates an allow-listed map-algebra expression over one or more rasters via <c>raster.map-algebra</c>.</summary>
    public static async Task<HonuaProcessResults> MapAlgebraAsync(
        this IHonuaProcessesClient client,
        HonuaMapAlgebraRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(request);

        var inputs = BuildMapAlgebraInputs(request);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(MapAlgebraProcessId, inputs, request.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Computes a named spectral index (NDVI, NDWI, NDBI, SAVI, EVI) via <c>raster.spectral-index</c>.</summary>
    public static async Task<HonuaProcessResults> SpectralIndexAsync(
        this IHonuaProcessesClient client,
        HonuaSpectralIndexRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(request);

        var inputs = BuildSpectralIndexInputs(request);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(SpectralIndexProcessId, inputs, request.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Computes a binary terrain visibility raster from a DEM and observer point via <c>surface.viewshed</c>.</summary>
    public static async Task<HonuaProcessResults> ViewshedAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaViewshedOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = BuildViewshedInputs(source, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(ViewshedProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Computes a terrain slope raster from an elevation DEM via <c>surface.slope</c>.</summary>
    public static async Task<HonuaProcessResults> SlopeAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaSlopeOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);

        var resolved = options ?? new HonuaSlopeOptions();
        var inputs = BuildSlopeInputs(source, resolved);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(SlopeProcessId, inputs, resolved.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Generates elevation contour lines from a DEM via <c>surface.contour</c>.</summary>
    public static async Task<HonuaProcessResults> ContourAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaContourOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = BuildContourInputs(source, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(ContourProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    private static Dictionary<string, JsonElement> BuildZonalStatisticsInputs(
        HonuaRasterReference source,
        HonuaZonalStatisticsRequest request)
    {
        ArgumentNullException.ThrowIfNull(request.Zones);
        if (request.Zones.Kind != HonuaLayerReferenceKind.InlineGeoJson || string.IsNullOrWhiteSpace(request.Zones.InlineGeoJson))
        {
            throw new ArgumentException(
                $"Zonal statistics requires an InlineGeoJson zones layer reference; got '{request.Zones.Kind}'.",
                nameof(request));
        }

        if (request.Zones.SelectsNoRows)
        {
            throw new ArgumentException("Zonal statistics requires at least one zone, and the object ID list of the zones is empty.", nameof(request));
        }

        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal)
        {
            ["zones"] = HonuaLayerDestination.SerializeString(
                Convert.ToBase64String(Encoding.UTF8.GetBytes(request.Zones.ToFeatures("Zonal statistics"))))
        };

        if (request.ZonesLayerId is { } zonesLayerId)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(zonesLayerId, nameof(request.ZonesLayerId));
            inputs["zonesLayerId"] = HonuaLayerDestination.SerializeString(zonesLayerId.ToString(CultureInfo.InvariantCulture));
        }

        if (request.Band is { } band)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(band, 1, nameof(request.Band));
            inputs["band"] = HonuaLayerDestination.SerializeString(band.ToString(CultureInfo.InvariantCulture));
        }

        if (HonuaLayerReference.FormatFieldList(request.Statistics) is { } stats)
        {
            inputs["statistics"] = HonuaLayerDestination.SerializeString(stats);
        }

        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildMapAlgebraInputs(HonuaMapAlgebraRequest request)
    {
        ArgumentNullException.ThrowIfNull(request.Sources);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Expression);

        if (request.Sources.Count == 0 || request.Sources.Count > MaxMapAlgebraSources)
        {
            throw new ArgumentOutOfRangeException(
                nameof(request),
                request.Sources.Count,
                $"Map algebra requires between 1 and {MaxMapAlgebraSources} source rasters.");
        }

        var encodedSources = new string[request.Sources.Count];
        for (var i = 0; i < request.Sources.Count; i++)
        {
            ArgumentNullException.ThrowIfNull(request.Sources[i]);
            encodedSources[i] = request.Sources[i].ToInlineBase64(MapAlgebraProcessId);
        }

        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["sources"] = HonuaLayerDestination.SerializeString(string.Join("|", encodedSources)),
            ["expression"] = HonuaLayerDestination.SerializeString(request.Expression.Trim())
        };

        if (!string.IsNullOrWhiteSpace(request.DataType))
        {
            inputs["dataType"] = HonuaLayerDestination.SerializeString(request.DataType.Trim());
        }

        if (request.NoData is { } noData)
        {
            inputs["noData"] = HonuaLayerDestination.SerializeString(FormatFiniteNumber(noData, nameof(request.NoData)));
        }

        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildSpectralIndexInputs(HonuaSpectralIndexRequest request)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Index);
        var index = request.Index.Trim().ToUpperInvariant();
        ValidateSpectralIndexPreset(index, request);

        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["index"] = HonuaLayerDestination.SerializeString(index)
        };

        AddOptionalBand(inputs, "red", request.Red);
        AddOptionalBand(inputs, "nir", request.Nir);
        AddOptionalBand(inputs, "green", request.Green);
        AddOptionalBand(inputs, "swir", request.Swir);
        AddOptionalBand(inputs, "blue", request.Blue);

        if (request.SoilFactor is { } soilFactor)
        {
            if (!double.IsFinite(soilFactor) || soilFactor is < 0d or > 1d)
            {
                throw new ArgumentOutOfRangeException(nameof(request), soilFactor, "SoilFactor (L) must be between 0 and 1.");
            }

            inputs["L"] = HonuaLayerDestination.SerializeString(FormatFiniteNumber(soilFactor, nameof(request.SoilFactor)));
        }

        if (request.NoData is { } noData)
        {
            inputs["noData"] = HonuaLayerDestination.SerializeString(FormatFiniteNumber(noData, nameof(request.NoData)));
        }

        return inputs;
    }

    private static void ValidateSpectralIndexPreset(string index, HonuaSpectralIndexRequest request)
    {
        var missing = index switch
        {
            "NDVI" or "SAVI" => CheckBands((request.Nir, "Nir"), (request.Red, "Red")),
            "NDWI" => CheckBands((request.Green, "Green"), (request.Nir, "Nir")),
            "NDBI" => CheckBands((request.Swir, "Swir"), (request.Nir, "Nir")),
            "EVI" => CheckBands((request.Nir, "Nir"), (request.Red, "Red"), (request.Blue, "Blue")),
            _ => throw new ArgumentException($"Unsupported spectral index '{request.Index}'. Allowed: NDVI, NDWI, NDBI, SAVI, EVI.", nameof(request))
        };

        if (missing is not null)
        {
            throw new ArgumentException($"Spectral index '{index}' requires band '{missing}'.", nameof(request));
        }
    }

    private static string? CheckBands(params (HonuaRasterReference? Band, string Name)[] required)
    {
        foreach (var (band, name) in required)
        {
            if (band is null)
            {
                return name;
            }
        }

        return null;
    }

    private static void AddOptionalBand(Dictionary<string, JsonElement> inputs, string key, HonuaRasterReference? band)
    {
        if (band is not null)
        {
            inputs[key] = HonuaLayerDestination.SerializeString(band.ToInlineBase64(SpectralIndexProcessId));
        }
    }

    private static Dictionary<string, JsonElement> BuildViewshedInputs(
        HonuaRasterReference source,
        HonuaViewshedOptions options)
    {
        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal)
        {
            ["observerX"] = HonuaLayerDestination.SerializeString(FormatFiniteNumber(options.ObserverX, nameof(options.ObserverX))),
            ["observerY"] = HonuaLayerDestination.SerializeString(FormatFiniteNumber(options.ObserverY, nameof(options.ObserverY)))
        };

        if (options.ObserverHeight is { } observerHeight)
        {
            inputs["observerHeight"] = HonuaLayerDestination.SerializeString(
                FormatNonNegativeNumber(observerHeight, nameof(options.ObserverHeight)));
        }

        if (options.TargetHeight is { } targetHeight)
        {
            inputs["targetHeight"] = HonuaLayerDestination.SerializeString(
                FormatNonNegativeNumber(targetHeight, nameof(options.TargetHeight)));
        }

        if (options.MaxDistance is { } maxDistance)
        {
            inputs["maxDistance"] = HonuaLayerDestination.SerializeString(
                FormatPositiveNumber(maxDistance, nameof(options.MaxDistance)));
        }

        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildSlopeInputs(
        HonuaRasterReference source,
        HonuaSlopeOptions options)
    {
        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(options.Units))
        {
            var units = options.Units.Trim();
            if (!string.Equals(units, "degrees", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(units, "degree", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(units, "percent", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException($"Unsupported slope units '{options.Units}'. Allowed: degrees, percent.", nameof(options));
            }

            inputs["units"] = HonuaLayerDestination.SerializeString(units);
        }

        if (options.ZFactor is { } zFactor)
        {
            inputs["zFactor"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(zFactor, nameof(options.ZFactor)));
        }

        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildContourInputs(
        HonuaRasterReference source,
        HonuaContourOptions options)
    {
        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal)
        {
            ["interval"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(options.Interval, nameof(options.Interval)))
        };

        if (options.BaseElevation is { } baseElevation)
        {
            inputs["base"] = HonuaLayerDestination.SerializeString(FormatFiniteNumber(baseElevation, nameof(options.BaseElevation)));
        }

        return inputs;
    }
}
