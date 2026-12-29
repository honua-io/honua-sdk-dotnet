// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

public static partial class HonuaGeoprocessingFluentExtensions
{
    internal const string MergeProcessId = "overlay.merge";
    internal const string SplitProcessId = "overlay.split";
    internal const string NearTableProcessId = "proximity.near-table";
    internal const string CalculateStatisticsProcessId = "statistics.calculate";
    internal const string FrequencyProcessId = "statistics.frequency";
    internal const string RoughnessProcessId = "surface.roughness";
    internal const string TopographicPositionIndexProcessId = "surface.rugosity-tpi";
    internal const string TerrainRuggednessIndexProcessId = "surface.rugosity-tri";
    internal const string ClipRasterProcessId = "raster.clip";
    internal const string ReprojectRasterProcessId = "raster.reproject";
    internal const string ReclassifyRasterProcessId = "raster.reclassify";

    private static readonly string[] AllowedRasterCalcDataTypes =
        ["Byte", "Int16", "UInt16", "Int32", "UInt32", "Float32", "Float64"];

    /// <summary>Combines two feature layers into a new union-schema output via <c>overlay.merge</c>.</summary>
    public static Task<HonuaProcessResults> MergeAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaLayerReference mergeLayer,
        CancellationToken cancellationToken = default)
        => client.MergeAsync(input, new HonuaOverlayRequest { Overlay = mergeLayer }, cancellationToken);

    /// <summary>Combines two feature layers with execution options via <c>overlay.merge</c>.</summary>
    public static Task<HonuaProcessResults> MergeAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaOverlayRequest request,
        CancellationToken cancellationToken = default)
        => RunOverlayAsync(
            client,
            new OverlayCall { Input = input, ProcessId = MergeProcessId, OverlayKey = "merge", Request = request },
            cancellationToken);

    /// <summary>Partitions an input layer by polygon zones or attribute values via <c>overlay.split</c>.</summary>
    public static async Task<HonuaProcessResults> SplitAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaSplitOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = BuildSplitInputs(input, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(SplitProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Generates a nearest-feature distance table via <c>proximity.near-table</c>.</summary>
    public static Task<HonuaProcessResults> NearTableAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaLayerReference nearLayer,
        CancellationToken cancellationToken = default)
        => client.NearTableAsync(input, new HonuaNearTableRequest { NearLayer = nearLayer }, cancellationToken);

    /// <summary>Generates a nearest-feature distance table with typed options via <c>proximity.near-table</c>.</summary>
    public static async Task<HonuaProcessResults> NearTableAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaNearTableRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(request);

        var inputs = BuildNearTableInputs(input, request);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(NearTableProcessId, inputs, request.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Computes whole-dataset descriptive statistics via <c>statistics.calculate</c>.</summary>
    public static async Task<HonuaProcessResults> CalculateStatisticsAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaCalculateStatisticsOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var fields = RequireFieldList(options.Fields, nameof(options), "At least one field is required.");
        var inputs = BuildOverlayPrimaryInputs(input, CalculateStatisticsProcessId);
        inputs["fields"] = HonuaLayerDestination.SerializeString(fields);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(CalculateStatisticsProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Computes frequency counts per distinct field combination via <c>statistics.frequency</c>.</summary>
    public static async Task<HonuaProcessResults> FrequencyAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaFrequencyOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var frequencyFields = RequireFieldList(options.FrequencyFields, nameof(options), "At least one frequency field is required.");
        var inputs = BuildOverlayPrimaryInputs(input, FrequencyProcessId);
        inputs["frequencyFields"] = HonuaLayerDestination.SerializeString(frequencyFields);
        if (HonuaLayerReference.FormatFieldList(options.SummaryFields) is { } summaryFields)
        {
            inputs["summaryFields"] = HonuaLayerDestination.SerializeString(summaryFields);
        }

        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(FrequencyProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Computes a terrain roughness raster via <c>surface.roughness</c>.</summary>
    public static Task<HonuaProcessResults> RoughnessAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaWindowedSurfaceOptions? options = null,
        CancellationToken cancellationToken = default)
        => RunWindowedSurfaceAsync(client, BuildWindowedSurfaceCall(RoughnessProcessId, source, options), cancellationToken);

    /// <summary>Computes a topographic position index raster via <c>surface.rugosity-tpi</c>.</summary>
    public static Task<HonuaProcessResults> TopographicPositionIndexAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaWindowedSurfaceOptions? options = null,
        CancellationToken cancellationToken = default)
        => RunWindowedSurfaceAsync(client, BuildWindowedSurfaceCall(TopographicPositionIndexProcessId, source, options), cancellationToken);

    /// <summary>Computes a terrain ruggedness index raster via <c>surface.rugosity-tri</c>.</summary>
    public static Task<HonuaProcessResults> TerrainRuggednessIndexAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaWindowedSurfaceOptions? options = null,
        CancellationToken cancellationToken = default)
        => RunWindowedSurfaceAsync(client, BuildWindowedSurfaceCall(TerrainRuggednessIndexProcessId, source, options), cancellationToken);

    /// <summary>Clips a raster to a base64-encoded WKB boundary geometry via <c>raster.clip</c>.</summary>
    public static async Task<HonuaProcessResults> ClipRasterAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaClipRasterOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = BuildClipRasterInputs(source, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(ClipRasterProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Reprojects a raster to a target spatial reference via <c>raster.reproject</c>.</summary>
    public static async Task<HonuaProcessResults> ReprojectRasterAsync(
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
            new ProcessStepCall(ReprojectRasterProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Reclassifies raster pixel values using a semicolon-separated remap table via <c>raster.reclassify</c>.</summary>
    public static async Task<HonuaProcessResults> ReclassifyRasterAsync(
        this IHonuaProcessesClient client,
        HonuaRasterReference source,
        HonuaReclassifyRasterOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = BuildReclassifyRasterInputs(source, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(ReclassifyRasterProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    private static Dictionary<string, JsonElement> BuildSplitInputs(HonuaLayerReference input, HonuaSplitOptions options)
    {
        var hasSplitField = !string.IsNullOrWhiteSpace(options.SplitField);
        if (options.SplitLayer is null && !hasSplitField)
        {
            throw new ArgumentException("Split requires either SplitLayer or SplitField.", nameof(options));
        }

        var inputs = BuildOverlayPrimaryInputs(input, SplitProcessId);
        if (options.SplitLayer is not null)
        {
            inputs["split"] = options.SplitLayer.ToFeatureInput(SplitProcessId);
        }

        if (hasSplitField)
        {
            inputs["splitField"] = HonuaLayerDestination.SerializeString(options.SplitField!.Trim());
        }

        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildNearTableInputs(HonuaLayerReference input, HonuaNearTableRequest request)
    {
        ArgumentNullException.ThrowIfNull(request.NearLayer);
        var inputs = BuildOverlayPrimaryInputs(input, NearTableProcessId);
        inputs["near"] = request.NearLayer.ToFeatureInput(NearTableProcessId);

        if (!string.IsNullOrWhiteSpace(request.InputIdField))
        {
            inputs["inputIdField"] = HonuaLayerDestination.SerializeString(request.InputIdField.Trim());
        }

        if (!string.IsNullOrWhiteSpace(request.NearIdField))
        {
            inputs["nearIdField"] = HonuaLayerDestination.SerializeString(request.NearIdField.Trim());
        }

        if (request.SearchRadius is { } radius)
        {
            inputs["searchRadius"] = HonuaLayerDestination.SerializeString(FormatNonNegativeNumber(radius, nameof(request.SearchRadius)));
        }

        return inputs;
    }

    private static ProcessStepCall BuildWindowedSurfaceCall(
        string processId,
        HonuaRasterReference source,
        HonuaWindowedSurfaceOptions? options)
    {
        ArgumentNullException.ThrowIfNull(source);
        var resolved = options ?? new HonuaWindowedSurfaceOptions();
        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal);
        if (resolved.WindowRadius is { } windowRadius)
        {
            if (windowRadius != 1)
            {
                throw new ArgumentOutOfRangeException(nameof(options), windowRadius, "WindowRadius must currently be 1.");
            }

            inputs["windowRadius"] = HonuaLayerDestination.SerializeString(windowRadius.ToString(CultureInfo.InvariantCulture));
        }

        return new ProcessStepCall(processId, inputs, resolved.Execution);
    }

    private static async Task<HonuaProcessResults> RunWindowedSurfaceAsync(
        IHonuaProcessesClient client,
        ProcessStepCall call,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        var (_, results) = await ExecuteProcessStepAsync(client, call, cancellationToken).ConfigureAwait(false);
        return results;
    }

    private static Dictionary<string, JsonElement> BuildClipRasterInputs(HonuaRasterReference source, HonuaClipRasterOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.BoundaryWkbBase64);
        var trimmed = options.BoundaryWkbBase64.Trim();
        var decoded = new byte[(trimmed.Length * 3 / 4) + 3];
        if (!Convert.TryFromBase64String(trimmed, decoded, out var written) || written <= 0)
        {
            throw new ArgumentException("BoundaryWkbBase64 must be a non-empty valid base64-encoded WKB payload.", nameof(options));
        }

        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal)
        {
            ["boundary"] = HonuaLayerDestination.SerializeString(trimmed),
        };

        if (options.BoundarySrid is { } boundarySrid)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(boundarySrid, nameof(options));
            inputs["boundarySrid"] = HonuaLayerDestination.SerializeString(boundarySrid.ToString(CultureInfo.InvariantCulture));
        }

        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildReprojectRasterInputs(HonuaRasterReference source, HonuaReprojectRasterOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.TargetSrid, nameof(options));
        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal)
        {
            ["targetSrid"] = HonuaLayerDestination.SerializeString(options.TargetSrid.ToString(CultureInfo.InvariantCulture)),
        };

        AddResamplingInput(inputs, options.Resampling, nameof(options));
        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildReclassifyRasterInputs(HonuaRasterReference source, HonuaReclassifyRasterOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Remap);
        var inputs = new Dictionary<string, JsonElement>(source.ToInputs(), StringComparer.Ordinal)
        {
            ["remap"] = HonuaLayerDestination.SerializeString(options.Remap.Trim()),
        };

        if (options.DefaultValue is { } defaultValue)
        {
            inputs["defaultValue"] = HonuaLayerDestination.SerializeString(FormatFiniteNumber(defaultValue, nameof(options.DefaultValue)));
        }

        if (!string.IsNullOrWhiteSpace(options.DataType))
        {
            var trimmed = options.DataType.Trim();
            var canonical = AllowedRasterCalcDataTypes.FirstOrDefault(
                type => type.Equals(trimmed, StringComparison.OrdinalIgnoreCase))
                ?? throw new ArgumentException(
                    $"Unsupported raster data type '{options.DataType}'. Allowed: {string.Join(", ", AllowedRasterCalcDataTypes)}.",
                    nameof(options));
            inputs["dataType"] = HonuaLayerDestination.SerializeString(canonical);
        }

        if (options.NoData is { } noData)
        {
            inputs["noData"] = HonuaLayerDestination.SerializeString(FormatFiniteNumber(noData, nameof(options.NoData)));
        }

        return inputs;
    }

    private static string RequireFieldList(IReadOnlyList<string>? fields, string paramName, string message)
    {
        var formatted = HonuaLayerReference.FormatFieldList(fields);
        return !string.IsNullOrWhiteSpace(formatted) ? formatted : throw new ArgumentException(message, paramName);
    }
}
