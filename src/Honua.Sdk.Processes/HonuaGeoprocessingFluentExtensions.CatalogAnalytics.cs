// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

public static partial class HonuaGeoprocessingFluentExtensions
{
    internal const string CatalogClusterProcessId = "analytics.cluster";
    internal const string CatalogDensityProcessId = "analytics.density";
    internal const string EnrichProcessId = "enrichment.enrich";
    internal const string GeometryFormatProcessId = "conversion.geometry-format";
    internal const string FeatureProjectProcessId = "conversion.feature-project";

    private static readonly string[] AllowedGeometryFormats = ["wkt", "geojson", "wkb", "ewkt"];
    private static readonly string[] AllowedDensityModes = ["hex", "hexgrid", "hex-grid", "square", "squaregrid", "square-grid"];
    private static readonly string[] AllowedEnrichmentMethods =
    [
        "intersects", "point-in-polygon", "point_in_polygon", "pip", "contains", "within",
        "within-distance", "within_distance", "dwithin",
        "nearest-neighbor", "nearest_neighbor", "nearest",
    ];
    private static readonly string[] AllowedEnrichmentPredicates = ["intersects", "contains", "within", "dwithin"];

    /// <summary>Clusters a catalog feature layer with DBSCAN or K-Means via <c>analytics.cluster</c>.</summary>
    public static async Task<HonuaProcessResults> ClusterCatalogAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaCatalogClusterOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = BuildCatalogClusterInputs(input, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(CatalogClusterProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Bins a catalog feature layer into a hex or square density grid via <c>analytics.density</c>.</summary>
    public static async Task<HonuaProcessResults> DensityCatalogAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaCatalogDensityOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = BuildCatalogDensityInputs(input, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(CatalogDensityProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Enriches catalog or staged features against a managed enrichment dataset via <c>enrichment.enrich</c>.</summary>
    public static async Task<HonuaProcessResults> EnrichFeaturesAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaEnrichProcessOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = BuildEnrichInputs(input, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(EnrichProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Converts a base64-encoded WKB or EWKB geometry into WKT, GeoJSON, WKB, or EWKT via <c>conversion.geometry-format</c>.</summary>
    public static async Task<HonuaProcessResults> ConvertGeometryFormatAsync(
        this IHonuaProcessesClient client,
        HonuaGeometryFormatOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = BuildGeometryFormatInputs(options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(GeometryFormatProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    /// <summary>Reprojects every feature in a catalog layer into a target SRID via <c>conversion.feature-project</c>.</summary>
    public static async Task<HonuaProcessResults> ProjectFeatureLayerAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaFeatureProjectOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(options);

        var inputs = BuildFeatureProjectInputs(input, options);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(FeatureProjectProcessId, inputs, options.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    private static Dictionary<string, JsonElement> BuildCatalogClusterInputs(
        HonuaLayerReference input,
        HonuaCatalogClusterOptions options)
    {
        RequireCatalogLayer(input, CatalogClusterProcessId, nameof(input));
        if (!options.ReturnHullPerCluster && !string.IsNullOrWhiteSpace(options.OutStatistics))
        {
            throw new ArgumentException("OutStatistics requires ReturnHullPerCluster to be true.", nameof(options));
        }

        var algorithm = NormalizeClusterAlgorithm(options.Algorithm);
        var inputs = input.ToInputs(DeclaredInputs.StoredLayer(CatalogClusterProcessId));
        inputs["algorithm"] = HonuaLayerDestination.SerializeString(algorithm);

        if (string.Equals(algorithm, "dbscan", StringComparison.Ordinal))
        {
            AddDbscanInputs(inputs, new HonuaClusterOptions
            {
                Algorithm = algorithm,
                Eps = options.Eps,
                MinPoints = options.MinPoints,
            });
        }
        else
        {
            AddKMeansInputs(inputs, new HonuaClusterOptions
            {
                Algorithm = algorithm,
                K = options.K,
            });
        }

        if (options.ReturnHullPerCluster)
        {
            inputs["returnHullPerCluster"] = HonuaLayerDestination.SerializeString("true");
        }

        if (!string.IsNullOrWhiteSpace(options.OutStatistics))
        {
            inputs["outStatistics"] = HonuaLayerDestination.SerializeString(options.OutStatistics.Trim());
        }

        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildCatalogDensityInputs(
        HonuaLayerReference input,
        HonuaCatalogDensityOptions options)
    {
        RequireCatalogLayer(input, CatalogDensityProcessId, nameof(input));
        var mode = string.IsNullOrWhiteSpace(options.Mode)
            ? "hex"
            : CanonicalizeToken(options.Mode, AllowedDensityModes, "density mode", nameof(options));

        var inputs = input.ToInputs(DeclaredInputs.StoredLayer(CatalogDensityProcessId));
        inputs["mode"] = HonuaLayerDestination.SerializeString(mode);
        inputs["cellSize"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(options.CellSize, nameof(options)));
        if (!string.IsNullOrWhiteSpace(options.WeightField))
        {
            inputs["weightField"] = HonuaLayerDestination.SerializeString(options.WeightField.Trim());
        }

        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildEnrichInputs(
        HonuaLayerReference input,
        HonuaEnrichProcessOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.DatasetId);
        var inputs = BuildEnrichSourceInputs(input, options);
        inputs["datasetId"] = HonuaLayerDestination.SerializeString(options.DatasetId.Trim());
        AddEnrichOptions(inputs, options);
        return inputs;
    }

    private static Dictionary<string, JsonElement> BuildEnrichSourceInputs(
        HonuaLayerReference input,
        HonuaEnrichProcessOptions options)
    {
        if (input.Kind == HonuaLayerReferenceKind.CatalogLayer)
        {
            var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
            {
                ["layerId"] = HonuaLayerDestination.SerializeString(input.LayerId!.Value.ToString(CultureInfo.InvariantCulture)),
            };
            var where = SqlFilter.And(input.Where, input.Selection?.Where);
            if (where is not null)
            {
                inputs["where"] = HonuaLayerDestination.SerializeString(where);
            }

            if (options.Bbox is { Count: > 0 } bbox)
            {
                inputs["bbox"] = HonuaLayerDestination.SerializeString(FormatBbox(bbox, nameof(options)));
            }

            return inputs;
        }

        if (!input.HoldsItsOwnFeatures)
        {
            throw new ArgumentException(
                $"{EnrichProcessId} requires a CatalogLayer, InlineGeoJson, or ArtifactRef layer reference; got '{input.Kind}'.",
                nameof(input));
        }

        if (options.Bbox is { Count: > 0 })
        {
            throw new ArgumentException("Bbox is valid only for CatalogLayer sources on enrichment.enrich.", nameof(options));
        }

        return new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["input"] = input.ToFeatureInput(EnrichProcessId),
        };
    }

    private static void AddEnrichOptions(Dictionary<string, JsonElement> inputs, HonuaEnrichProcessOptions options)
    {
        if (!string.IsNullOrWhiteSpace(options.Method))
        {
            inputs["method"] = HonuaLayerDestination.SerializeString(
                CanonicalizeToken(options.Method, AllowedEnrichmentMethods, "enrichment method", nameof(options)));
        }

        if (!string.IsNullOrWhiteSpace(options.Predicate))
        {
            inputs["predicate"] = HonuaLayerDestination.SerializeString(
                CanonicalizeToken(options.Predicate, AllowedEnrichmentPredicates, "enrichment predicate", nameof(options)));
        }

        if (options.Distance is { } distance)
        {
            inputs["distance"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(distance, nameof(options)));
        }

        if (HonuaLayerReference.FormatFieldList(options.OutputFields) is { } outputFields)
        {
            inputs["outputFields"] = HonuaLayerDestination.SerializeString(outputFields);
        }

        if (HonuaLayerReference.FormatFieldList(options.Aggregates, ";") is { } aggregates)
        {
            inputs["aggregates"] = HonuaLayerDestination.SerializeString(aggregates);
        }

        if (options.MaxInputFeatures is { } maxInput)
        {
            inputs["maxInputFeatures"] = FormatBoundedInt(maxInput, 1_000_000, "maxInputFeatures", nameof(options));
        }

        if (options.MaxCarriedMatchValues is { } maxCarried)
        {
            inputs["maxCarriedMatchValues"] = FormatBoundedInt(maxCarried, int.MaxValue, "maxCarriedMatchValues", nameof(options));
        }
    }

    private static JsonElement FormatBoundedInt(int limit, int maxValue, string key, string paramName)
    {
        if (limit < 1 || limit > maxValue)
        {
            throw new ArgumentOutOfRangeException(paramName, limit, $"{key} must be between 1 and {maxValue}.");
        }

        return HonuaLayerDestination.SerializeString(limit.ToString(CultureInfo.InvariantCulture));
    }

    private static string FormatBbox(IReadOnlyList<double> bbox, string paramName)
    {
        if (bbox.Count != 4 || !bbox.All(double.IsFinite))
        {
            throw new ArgumentException("Bbox must contain exactly four finite coordinates (minx,miny,maxx,maxy).", paramName);
        }

        return string.Join(',', bbox.Select(v => v.ToString(CultureInfo.InvariantCulture)));
    }

    private static Dictionary<string, JsonElement> BuildGeometryFormatInputs(HonuaGeometryFormatOptions options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(options.GeometryWkbBase64);
        var trimmed = options.GeometryWkbBase64.Trim();
        var buffer = new byte[(trimmed.Length * 3 / 4) + 3];
        if (!Convert.TryFromBase64String(trimmed, buffer, out var written) || written == 0)
        {
            throw new ArgumentException("GeometryWkbBase64 must be non-empty valid base64-encoded WKB or EWKB.", nameof(options));
        }

        var target = CanonicalizeToken(options.Target, AllowedGeometryFormats, "geometry format", nameof(options));
        return new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["geometry"] = HonuaLayerDestination.SerializeString(trimmed),
            ["target"] = HonuaLayerDestination.SerializeString(target),
        };
    }

    private static Dictionary<string, JsonElement> BuildFeatureProjectInputs(
        HonuaLayerReference input,
        HonuaFeatureProjectOptions options)
    {
        RequireCatalogLayer(input, FeatureProjectProcessId, nameof(input));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.TargetSrid, nameof(options));
        return new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["layerId"] = HonuaLayerDestination.SerializeString(input.LayerId!.Value.ToString(CultureInfo.InvariantCulture)),
            ["targetSrid"] = HonuaLayerDestination.SerializeString(options.TargetSrid.ToString(CultureInfo.InvariantCulture)),
        };
    }

    private static void RequireCatalogLayer(HonuaLayerReference input, string processId, string paramName)
    {
        if (input.Kind != HonuaLayerReferenceKind.CatalogLayer)
        {
            throw new ArgumentException($"{processId} requires a CatalogLayer reference; got '{input.Kind}'.", paramName);
        }
    }
}
