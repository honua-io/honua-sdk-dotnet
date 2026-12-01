// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

public static partial class HonuaGeoprocessingFluentExtensions
{
    internal const string SummarizeProcessId = "statistics.summarize";
    internal const string NearProcessId = "proximity.near";
    internal const string ManagedClusterProcessId = "analytics.cluster-managed";
    internal const string ManagedDensityProcessId = "analytics.density-managed";
    internal const string ManagedHotspotProcessId = "analytics.hotspot-managed";

    /// <summary>Computes per-group summary statistics over a layer via <c>statistics.summarize</c>.</summary>
    public static async Task<HonuaProcessResults> SummarizeAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaSummarizeOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);

        var resolved = options ?? new HonuaSummarizeOptions();
        var (processId, inputs) = ResolveSummarizeStep(input, resolved);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(processId, inputs, resolved.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Computes nearest-feature distances to a reference layer via <c>proximity.near</c>.</summary>
    public static Task<HonuaProcessResults> NearAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaLayerReference nearLayer,
        CancellationToken cancellationToken = default)
        => client.NearAsync(input, new HonuaNearRequest { NearLayer = nearLayer }, cancellationToken);

    /// <summary>Computes nearest-feature distances with typed search-radius and ID-field options via <c>proximity.near</c>.</summary>
    public static async Task<HonuaProcessResults> NearAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaNearRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(request);

        var (processId, inputs) = ResolveNearStep(input, request);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(processId, inputs, request.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Clusters features with DBSCAN or K-Means via <c>analytics.cluster-managed</c>.</summary>
    public static async Task<HonuaProcessResults> ClusterAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaClusterOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var (processId, inputs) = ResolveClusterStep(input, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(processId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Bins features into a hex or square density grid via <c>analytics.density-managed</c>.</summary>
    public static async Task<HonuaProcessResults> DensityAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaDensityOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var (processId, inputs) = ResolveDensityStep(input, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(processId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Computes Getis-Ord Gi* hot spot statistics per feature via <c>analytics.hotspot-managed</c>.</summary>
    public static async Task<HonuaProcessResults> HotspotAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaHotspotOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var (processId, inputs) = ResolveHotspotStep(input, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(processId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    internal static (string ProcessId, Dictionary<string, JsonElement> Inputs) ResolveSummarizeStep(
        HonuaLayerReference input,
        HonuaSummarizeOptions options)
    {
        var inputs = BuildManagedVectorInput(input, SummarizeProcessId);
        if (HonuaLayerReference.FormatFieldList(options.CaseFields) is { } caseFields)
        {
            inputs["caseFields"] = HonuaLayerDestination.SerializeString(caseFields);
        }

        if (FormatSemicolonList(options.Statistics) is { } statistics)
        {
            inputs["statistics"] = HonuaLayerDestination.SerializeString(statistics);
        }

        return (SummarizeProcessId, inputs);
    }

    internal static (string ProcessId, Dictionary<string, JsonElement> Inputs) ResolveNearStep(
        HonuaLayerReference input,
        HonuaNearRequest request)
    {
        ArgumentNullException.ThrowIfNull(request.NearLayer);
        var inputs = BuildManagedVectorInput(input, NearProcessId);
        inputs["near"] = HonuaLayerDestination.SerializeString(request.NearLayer.ToOverlayUri(NearProcessId));

        if (!string.IsNullOrWhiteSpace(request.NearIdField))
        {
            inputs["nearIdField"] = HonuaLayerDestination.SerializeString(request.NearIdField.Trim());
        }

        if (request.SearchRadius is { } radius)
        {
            inputs["searchRadius"] = HonuaLayerDestination.SerializeString(FormatFiniteNumber(radius, nameof(request.SearchRadius)));
        }

        return (NearProcessId, inputs);
    }

    internal static (string ProcessId, Dictionary<string, JsonElement> Inputs) ResolveClusterStep(
        HonuaLayerReference input,
        HonuaClusterOptions options)
    {
        var algorithm = NormalizeClusterAlgorithm(options.Algorithm);
        var inputs = BuildManagedVectorInput(input, ManagedClusterProcessId);
        inputs["algorithm"] = HonuaLayerDestination.SerializeString(algorithm);

        if (string.Equals(algorithm, "dbscan", StringComparison.Ordinal))
        {
            AddDbscanInputs(inputs, options);
        }
        else
        {
            AddKMeansInputs(inputs, options);
        }

        return (ManagedClusterProcessId, inputs);
    }

    internal static (string ProcessId, Dictionary<string, JsonElement> Inputs) ResolveDensityStep(
        HonuaLayerReference input,
        HonuaDensityOptions options)
    {
        var mode = string.IsNullOrWhiteSpace(options.Mode) ? "hex" : options.Mode.Trim();
        var inputs = BuildManagedVectorInput(input, ManagedDensityProcessId);
        inputs["mode"] = HonuaLayerDestination.SerializeString(mode);
        inputs["cellSize"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(options.CellSize, nameof(options.CellSize)));

        if (!string.IsNullOrWhiteSpace(options.WeightField))
        {
            inputs["weightField"] = HonuaLayerDestination.SerializeString(options.WeightField.Trim());
        }

        return (ManagedDensityProcessId, inputs);
    }

    internal static (string ProcessId, Dictionary<string, JsonElement> Inputs) ResolveHotspotStep(
        HonuaLayerReference input,
        HonuaHotspotOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Field);
        var inputs = BuildManagedVectorInput(input, ManagedHotspotProcessId);
        inputs["field"] = HonuaLayerDestination.SerializeString(options.Field.Trim());
        inputs["distanceBand"] = HonuaLayerDestination.SerializeString(
            FormatPositiveNumber(options.DistanceBand, nameof(options.DistanceBand)));
        return (ManagedHotspotProcessId, inputs);
    }

    private static string NormalizeClusterAlgorithm(string? algorithm)
    {
        var value = string.IsNullOrWhiteSpace(algorithm) ? "dbscan" : algorithm.Trim();
        if (string.Equals(value, "dbscan", StringComparison.OrdinalIgnoreCase))
        {
            return "dbscan";
        }

        if (string.Equals(value, "kmeans", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(value, "k-means", StringComparison.OrdinalIgnoreCase))
        {
            return "kmeans";
        }

        throw new ArgumentException($"Unsupported clustering algorithm '{algorithm}'. Expected 'dbscan' or 'kmeans'.", nameof(algorithm));
    }

    private static void AddDbscanInputs(Dictionary<string, JsonElement> inputs, HonuaClusterOptions options)
    {
        if (options.Eps is not { } eps)
        {
            throw new ArgumentException("Eps is required when clustering algorithm is 'dbscan'.", nameof(options));
        }

        if (options.MinPoints is not { } minPoints)
        {
            throw new ArgumentException("MinPoints is required when clustering algorithm is 'dbscan'.", nameof(options));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(minPoints, 1, nameof(options.MinPoints));
        inputs["eps"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(eps, nameof(options.Eps)));
        inputs["minPoints"] = HonuaLayerDestination.SerializeString(minPoints.ToString(CultureInfo.InvariantCulture));
    }

    private static void AddKMeansInputs(Dictionary<string, JsonElement> inputs, HonuaClusterOptions options)
    {
        if (options.K is not { } k)
        {
            throw new ArgumentException("K is required when clustering algorithm is 'kmeans'.", nameof(options));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(k, 1, nameof(options.K));
        inputs["k"] = HonuaLayerDestination.SerializeString(k.ToString(CultureInfo.InvariantCulture));
    }

    private static bool IsManagedVectorInput(HonuaLayerReference reference)
        => reference.Kind is HonuaLayerReferenceKind.InlineGeoJson or HonuaLayerReferenceKind.ArtifactRef;

    private static Dictionary<string, JsonElement> BuildManagedVectorInput(HonuaLayerReference input, string processId)
        => new(StringComparer.Ordinal)
        {
            ["input"] = HonuaLayerDestination.SerializeString(input.ToOverlayUri(processId))
        };

    internal static string FormatPositiveNumber(double value, string paramName)
    {
        if (!double.IsFinite(value) || value <= 0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, $"{paramName} must be a positive finite number.");
        }

        return value.ToString("G17", CultureInfo.InvariantCulture);
    }

    internal static string FormatNonNegativeNumber(double value, string paramName)
    {
        if (!double.IsFinite(value) || value < 0)
        {
            throw new ArgumentOutOfRangeException(paramName, value, $"{paramName} must be a non-negative finite number.");
        }

        return value.ToString("G17", CultureInfo.InvariantCulture);
    }

    private static string? FormatSemicolonList(IReadOnlyList<string>? items)
    {
        if (items is null || items.Count == 0)
        {
            return null;
        }

        var cleaned = items
            .Where(item => !string.IsNullOrWhiteSpace(item))
            .Select(item => item.Trim())
            .ToArray();
        return cleaned.Length > 0 ? string.Join(";", cleaned) : null;
    }
}
