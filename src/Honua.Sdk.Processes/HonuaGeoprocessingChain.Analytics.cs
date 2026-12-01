// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;

namespace Honua.Sdk.Processes;

public sealed partial class HonuaGeoprocessingChain
{
    /// <summary>Appends a spatial join step (<c>analytics.spatial-join</c> or <c>analytics.spatial-join-managed</c>).</summary>
    public HonuaGeoprocessingChain SpatialJoin(
        HonuaLayerReference joinLayer,
        HonuaGeoprocessingExecutionOptions? execution = null)
        => SpatialJoin(new HonuaSpatialJoinRequest { JoinLayer = joinLayer, Execution = execution });

    /// <summary>Appends a spatial join step with typed predicate and aggregation options.</summary>
    public HonuaGeoprocessingChain SpatialJoin(HonuaSpatialJoinRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.JoinLayer);
        return AppendResolved(
            "spatial-join",
            current => HonuaGeoprocessingFluentExtensions.ResolveSpatialJoinStep(current, request),
            request.Execution);
    }

    /// <summary>Appends a summary statistics step (<c>statistics.summarize</c>).</summary>
    public HonuaGeoprocessingChain Summarize(HonuaSummarizeOptions? options = null)
    {
        var resolved = options ?? new HonuaSummarizeOptions();
        return AppendResolved(
            "summarize",
            current => HonuaGeoprocessingFluentExtensions.ResolveSummarizeStep(current, resolved),
            resolved.Execution);
    }

    /// <summary>Appends a nearest-feature distance step (<c>proximity.near</c>).</summary>
    public HonuaGeoprocessingChain Near(
        HonuaLayerReference nearLayer,
        HonuaGeoprocessingExecutionOptions? execution = null)
        => Near(new HonuaNearRequest { NearLayer = nearLayer, Execution = execution });

    /// <summary>Appends a nearest-feature distance step with typed options (<c>proximity.near</c>).</summary>
    public HonuaGeoprocessingChain Near(HonuaNearRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.NearLayer);
        return AppendResolved(
            "near",
            current => HonuaGeoprocessingFluentExtensions.ResolveNearStep(current, request),
            request.Execution);
    }

    /// <summary>Appends a spatial clustering step (<c>analytics.cluster-managed</c>).</summary>
    public HonuaGeoprocessingChain Cluster(HonuaClusterOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return AppendResolved(
            "cluster",
            current => HonuaGeoprocessingFluentExtensions.ResolveClusterStep(current, options),
            options.Execution);
    }

    /// <summary>Appends a density binning step (<c>analytics.density-managed</c>).</summary>
    public HonuaGeoprocessingChain Density(HonuaDensityOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return AppendResolved(
            "density",
            current => HonuaGeoprocessingFluentExtensions.ResolveDensityStep(current, options),
            options.Execution);
    }

    /// <summary>Appends a Getis-Ord Gi* hot spot analysis step (<c>analytics.hotspot-managed</c>).</summary>
    public HonuaGeoprocessingChain Hotspot(HonuaHotspotOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return AppendResolved(
            "hotspot",
            current => HonuaGeoprocessingFluentExtensions.ResolveHotspotStep(current, options),
            options.Execution);
    }

    private HonuaGeoprocessingChain AppendResolved(
        string kind,
        Func<HonuaLayerReference, (string ProcessId, Dictionary<string, JsonElement> Inputs)> resolver,
        HonuaGeoprocessingExecutionOptions? execution)
    {
        return Append(new PlannedStep
        {
            Kind = kind,
            Dispatch = StepDispatchKind.Resolved,
            Parameters = EmptyParameters,
            Resolver = resolver,
            Execution = execution
        });
    }
}
