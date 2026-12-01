// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes;

public static partial class HonuaGeoprocessingFluentExtensions
{
    internal const string SpatialJoinProcessId = "analytics.spatial-join";
    internal const string ManagedSpatialJoinProcessId = "analytics.spatial-join-managed";

    /// <summary>Spatially joins a target layer against a join layer via <c>analytics.spatial-join</c> or <c>analytics.spatial-join-managed</c>.</summary>
    public static Task<HonuaProcessResults> SpatialJoinAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaLayerReference joinLayer,
        CancellationToken cancellationToken = default)
        => client.SpatialJoinAsync(input, new HonuaSpatialJoinRequest { JoinLayer = joinLayer }, cancellationToken);

    /// <summary>Spatially joins a target layer against a join layer with typed predicate and aggregation options.</summary>
    public static async Task<HonuaProcessResults> SpatialJoinAsync(
        this IHonuaProcessesClient client,
        HonuaLayerReference input,
        HonuaSpatialJoinRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(request);

        var (processId, inputs) = ResolveSpatialJoinStep(input, request);
        var (_, results) = await ExecuteProcessStepAsync(
            client,
            new ProcessStepCall(processId, inputs, request.Execution),
            cancellationToken).ConfigureAwait(false);
        return results;
    }

    internal static (string ProcessId, Dictionary<string, JsonElement> Inputs) ResolveSpatialJoinStep(
        HonuaLayerReference input,
        HonuaSpatialJoinRequest request)
    {
        ArgumentNullException.ThrowIfNull(request.JoinLayer);

        if (input.Kind == HonuaLayerReferenceKind.CatalogLayer && request.JoinLayer.Kind == HonuaLayerReferenceKind.CatalogLayer)
        {
            return (SpatialJoinProcessId, BuildCatalogSpatialJoinInputs(input, request));
        }

        if (IsManagedVectorInput(input) && IsManagedVectorInput(request.JoinLayer))
        {
            return (ManagedSpatialJoinProcessId, BuildManagedSpatialJoinInputs(input, request));
        }

        throw new ArgumentException(
            $"SpatialJoin requires both layers to be CatalogLayer, or both to be InlineGeoJson/ArtifactRef; got '{input.Kind}' and '{request.JoinLayer.Kind}'.",
            nameof(input));
    }

    private static Dictionary<string, JsonElement> BuildCatalogSpatialJoinInputs(
        HonuaLayerReference input,
        HonuaSpatialJoinRequest request)
    {
        ValidateCatalogSpatialJoinArgs(input, request);
        var inputs = new Dictionary<string, JsonElement>(StringComparer.Ordinal)
        {
            ["layerId"] = HonuaLayerDestination.SerializeString(input.LayerId!.Value.ToString(CultureInfo.InvariantCulture)),
            ["joinLayerId"] = HonuaLayerDestination.SerializeString(request.JoinLayer.LayerId!.Value.ToString(CultureInfo.InvariantCulture))
        };

        AddCatalogTargetFilters(inputs, input);
        AddCatalogJoinOptions(inputs, request);
        return inputs;
    }

    private static void ValidateCatalogSpatialJoinArgs(HonuaLayerReference input, HonuaSpatialJoinRequest request)
    {
        if (request.Statistics is { Count: > 0 })
        {
            throw new ArgumentException(
                "Statistics is supported only for managed spatial joins; use OutStatistics for catalog spatial joins.",
                nameof(request));
        }

        if (input.Selection?.Bbox is { Count: > 0 } || input.Selection?.OutFields is { Count: > 0 } ||
            input.OutputCrs is not null || input.Crs is not null)
        {
            throw new ArgumentException(
                "Catalog spatial join supports only layerId, where, and objectIds on the target layer reference.",
                nameof(input));
        }

        if (request.JoinLayer.Selection?.ObjectIds is { Count: > 0 } || request.JoinLayer.Selection?.Bbox is { Count: > 0 } ||
            request.JoinLayer.Selection?.OutFields is { Count: > 0 } || request.JoinLayer.OutputCrs is not null ||
            request.JoinLayer.Crs is not null)
        {
            throw new ArgumentException(
                "Catalog spatial join supports only layerId and where on the join layer reference.",
                nameof(request));
        }
    }

    private static void AddCatalogTargetFilters(Dictionary<string, JsonElement> inputs, HonuaLayerReference input)
    {
        var where = input.Where ?? input.Selection?.Where;
        if (!string.IsNullOrWhiteSpace(where))
        {
            inputs["where"] = HonuaLayerDestination.SerializeString(where);
        }

        if (input.Selection?.ObjectIds is { Count: > 0 } objectIds)
        {
            var joined = string.Join(",", objectIds.Select(id => id.ToString(CultureInfo.InvariantCulture)));
            inputs["objectIds"] = HonuaLayerDestination.SerializeString(joined);
        }
    }

    private static void AddCatalogJoinOptions(Dictionary<string, JsonElement> inputs, HonuaSpatialJoinRequest request)
    {
        var joinWhere = request.JoinWhere ?? request.JoinLayer.Where ?? request.JoinLayer.Selection?.Where;
        if (!string.IsNullOrWhiteSpace(joinWhere))
        {
            inputs["joinWhere"] = HonuaLayerDestination.SerializeString(joinWhere);
        }

        if (!string.IsNullOrWhiteSpace(request.Predicate))
        {
            inputs["predicate"] = HonuaLayerDestination.SerializeString(request.Predicate.Trim());
        }

        if (request.Distance is { } distance)
        {
            inputs["distance"] = HonuaLayerDestination.SerializeString(FormatPositiveNumber(distance, nameof(request.Distance)));
        }

        if (HonuaLayerReference.FormatFieldList(request.CarryFields) is { } carryFields)
        {
            inputs["carryFields"] = HonuaLayerDestination.SerializeString(carryFields);
        }

        if (!string.IsNullOrWhiteSpace(request.OutStatistics))
        {
            inputs["outStatistics"] = HonuaLayerDestination.SerializeString(request.OutStatistics);
        }
    }

    private static Dictionary<string, JsonElement> BuildManagedSpatialJoinInputs(
        HonuaLayerReference input,
        HonuaSpatialJoinRequest request)
    {
        if (request.Distance is not null || !string.IsNullOrWhiteSpace(request.JoinWhere) ||
            request.CarryFields is { Count: > 0 } || !string.IsNullOrWhiteSpace(request.OutStatistics))
        {
            throw new ArgumentException(
                "Distance, JoinWhere, CarryFields, and OutStatistics apply only to catalog spatial joins.",
                nameof(request));
        }

        var inputs = BuildManagedVectorInput(input, ManagedSpatialJoinProcessId);
        inputs["join"] = HonuaLayerDestination.SerializeString(request.JoinLayer.ToOverlayUri(ManagedSpatialJoinProcessId));

        if (!string.IsNullOrWhiteSpace(request.Predicate))
        {
            var predicate = request.Predicate.Trim();
            if (string.Equals(predicate, "dwithin", StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("Managed spatial join supports only intersects, contains, or within.", nameof(request));
            }

            inputs["predicate"] = HonuaLayerDestination.SerializeString(predicate);
        }

        if (HonuaLayerReference.FormatFieldList(request.Statistics, ";") is { } statistics)
        {
            inputs["statistics"] = HonuaLayerDestination.SerializeString(statistics);
        }

        return inputs;
    }
}
