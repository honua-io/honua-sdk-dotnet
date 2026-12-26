// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

public static partial class HonuaGeoprocessingFluentExtensions
{
    internal const string SimplifyLayerProcessId = "generalization.simplify-layer";
    internal const string EuclideanDistanceProcessId = "proximity.euclidean-distance";
    internal const string EuclideanAllocationProcessId = "proximity.euclidean-allocation";
    internal const string InterpolateIdwProcessId = "raster.interpolate-idw";
    internal const string InterpolateKrigingProcessId = "raster.interpolate-kriging";

    private static readonly string[] AllowedProximityUnits = ["GEO", "PIXEL"];
    private static readonly string[] AllowedKrigingModels = ["spherical", "exponential", "gaussian"];

    /// <summary>Simplifies geometries of a catalog layer via <c>generalization.simplify-layer</c>.</summary>
    public static async Task<HonuaProcessResults> SimplifyLayerAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaSimplifyLayerOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);
        if (input.Kind != HonuaLayerReferenceKind.CatalogLayer || input.LayerId is not { } layerId)
        {
            throw new ArgumentException("SimplifyLayer requires a catalog layer reference.", nameof(input));
        }

        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["layerId"] = HonuaLayerDestination.SerializeString(layerId.ToString(CultureInfo.InvariantCulture)),
            ["tolerance"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(options.Tolerance, nameof(options.Tolerance))),
        };
        if (options.PreserveTopology is { } preserveTopology)
        {
            inputs["preserveTopology"] = HonuaLayerDestination.SerializeString(preserveTopology ? "true" : "false");
        }

        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(SimplifyLayerProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Computes a Euclidean distance raster from non-zero or selected target pixels via <c>proximity.euclidean-distance</c>.</summary>
    public static Task<HonuaProcessResults> EuclideanDistanceAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaEuclideanProximityOptions? options = null,
        CancellationToken cancellationToken = default)
        => RunEuclideanProximityAsync(client, BuildProximityCall(EuclideanDistanceProcessId, source, options), cancellationToken);

    /// <summary>Computes a Euclidean allocation raster assigning each cell its nearest source id via <c>proximity.euclidean-allocation</c>.</summary>
    public static Task<HonuaProcessResults> EuclideanAllocationAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaEuclideanProximityOptions? options = null,
        CancellationToken cancellationToken = default)
        => RunEuclideanProximityAsync(client, BuildProximityCall(EuclideanAllocationProcessId, source, options), cancellationToken);

    /// <summary>Interpolates scattered points into a raster surface using IDW via <c>raster.interpolate-idw</c>.</summary>
    public static async Task<HonuaProcessResults> InterpolateIdwAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference points,
        HonuaIdwInterpolationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(points);

        var resolved = options ?? new HonuaIdwInterpolationOptions();
        var inputs = BuildIdwInputs(points, resolved);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(InterpolateIdwProcessId, inputs, resolved.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Interpolates scattered points into a raster surface using ordinary kriging via <c>raster.interpolate-kriging</c>.</summary>
    public static async Task<HonuaProcessResults> InterpolateKrigingAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference points,
        HonuaKrigingInterpolationOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(points);

        var resolved = options ?? new HonuaKrigingInterpolationOptions();
        var inputs = BuildKrigingInputs(points, resolved);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(InterpolateKrigingProcessId, inputs, resolved.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    private static ProcessStepCall BuildProximityCall(
        string processId,
        HonuaRasterReference source,
        HonuaEuclideanProximityOptions? options)
    {
        ArgumentNullException.ThrowIfNull(source);
        var resolved = options ?? new HonuaEuclideanProximityOptions();
        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal);
        if (resolved.MaxDistance is { } maxDistance)
        {
            inputs["maxDistance"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(maxDistance, nameof(options)));
        }

        if (!string.IsNullOrWhiteSpace(resolved.DistUnits))
        {
            inputs["distUnits"] = HonuaLayerDestination.SerializeString(
                CanonicalizeToken(resolved.DistUnits, AllowedProximityUnits, "distance unit", nameof(options)));
        }

        if (resolved.TargetValues is { Count: > 0 } targetValues)
        {
            inputs["values"] = HonuaLayerDestination.SerializeString(
                string.Join(',', targetValues.Select(v => v.ToString(CultureInfo.InvariantCulture))));
        }

        return new ProcessStepCall(processId, inputs, resolved.Execution);
    }

    private static async Task<HonuaProcessResults> RunEuclideanProximityAsync(
        IHonuaProcessesClient client,
        ProcessStepCall call,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        var (_, results) = await ExecuteProcessStepAsync(client, call, cancellationToken).ConfigureAwait(false);
        return results;
    }

    private static Dictionary<string, JsonElement> BuildIdwInputs(HonuaLayerReference points, HonuaIdwInterpolationOptions options)
    {
        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["points"] = EncodeInlineGeoJsonBase64(points, nameof(points)),
        };
        if (!string.IsNullOrWhiteSpace(options.ZField))
        {
            inputs["zField"] = HonuaLayerDestination.SerializeString(options.ZField.Trim());
        }

        if (options.Power is { } power)
        {
            inputs["power"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(power, nameof(options)));
        }

        if (options.Smoothing is { } smoothing)
        {
            if (!double.IsFinite(smoothing) || smoothing < 0d)
            {
                throw new ArgumentOutOfRangeException(nameof(options), smoothing, "Smoothing must be a non-negative finite number.");
            }

            inputs["smoothing"] = HonuaLayerDestination.SerializeString(smoothing.ToString(CultureInfo.InvariantCulture));
        }

        if (options.Radius is { } radius)
        {
            inputs["radius"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(radius, nameof(options)));
        }

        AddOptionalDimensions(inputs, options.Width, options.Height, nameof(options));
        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildKrigingInputs(HonuaLayerReference points, HonuaKrigingInterpolationOptions options)
    {
        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["points"] = EncodeInlineGeoJsonBase64(points, nameof(points)),
        };
        if (!string.IsNullOrWhiteSpace(options.ZField))
        {
            inputs["zField"] = HonuaLayerDestination.SerializeString(options.ZField.Trim());
        }

        if (!string.IsNullOrWhiteSpace(options.Model))
        {
            inputs["model"] = HonuaLayerDestination.SerializeString(
                CanonicalizeToken(options.Model, AllowedKrigingModels, "kriging model", nameof(options)));
        }

        AddKrigingVariogramInputs(inputs, options);
        if (options.Srid is { } srid)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(srid, nameof(options));
            inputs["srid"] = HonuaLayerDestination.SerializeString(srid.ToString(CultureInfo.InvariantCulture));
        }

        AddOptionalDimensions(inputs, options.Width, options.Height, nameof(options));
        return inputs;
    }

    private static void AddKrigingVariogramInputs(Dictionary<string, JsonElement> inputs, HonuaKrigingInterpolationOptions options)
    {
        if (options.Nugget is { } nugget)
        {
            if (!double.IsFinite(nugget) || nugget < 0d)
            {
                throw new ArgumentOutOfRangeException(nameof(options), nugget, "Nugget must be a non-negative finite number.");
            }

            inputs["nugget"] = HonuaLayerDestination.SerializeString(nugget.ToString(CultureInfo.InvariantCulture));
        }

        if (options.Sill is { } sill)
        {
            if (!double.IsFinite(sill) || sill <= 0d || (options.Nugget is { } n && sill < n))
            {
                throw new ArgumentOutOfRangeException(nameof(options), sill, "Sill must be positive and at least Nugget.");
            }

            inputs["sill"] = HonuaLayerDestination.SerializeString(sill.ToString(CultureInfo.InvariantCulture));
        }

        if (options.Range is { } range)
        {
            inputs["range"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(range, nameof(options)));
        }
    }

    private static void AddOptionalDimensions(Dictionary<string, JsonElement> inputs, int? width, int? height, string paramName)
    {
        if (width.HasValue != height.HasValue)
        {
            throw new ArgumentException("Width and Height must be supplied together.", paramName);
        }

        if (width is { } w && height is { } h)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(w, paramName);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(h, paramName);
            inputs["width"] = HonuaLayerDestination.SerializeString(w.ToString(CultureInfo.InvariantCulture));
            inputs["height"] = HonuaLayerDestination.SerializeString(h.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static JsonElement EncodeInlineGeoJsonBase64(HonuaLayerReference layer, string paramName)
    {
        if (layer.Kind != HonuaLayerReferenceKind.InlineGeoJson || string.IsNullOrWhiteSpace(layer.InlineGeoJson))
        {
            throw new ArgumentException("This process requires an InlineGeoJson layer reference.", paramName);
        }

        var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes(layer.InlineGeoJson));
        return HonuaLayerDestination.SerializeString(encoded);
    }

    private static string CanonicalizeToken(string value, string[] allowed, string label, string paramName)
    {
        var trimmed = value.Trim();
        return allowed.FirstOrDefault(token => token.Equals(trimmed, StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException(
                $"Unsupported {label} '{value}'. Allowed: {string.Join(", ", allowed)}.",
                paramName);
    }
}
