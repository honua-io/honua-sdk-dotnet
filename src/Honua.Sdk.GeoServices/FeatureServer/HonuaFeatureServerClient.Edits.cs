// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.GeoServices.FeatureServer;

public sealed partial class HonuaFeatureServerClient
{
    /// <summary>Applies add, update, and delete edits to the specified FeatureServer layer.</summary>
    public async Task<FeatureServerEditResponse> ApplyEditsAsync(
        string serviceId,
        int layerId,
        FeatureServerEditRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(serviceId);
        ArgumentNullException.ThrowIfNull(request);
        EnsureHasEdits(request);

        var parameters = BuildEditParams(request);
        var basePath = $"{ServicePath(serviceId)}/{layerId}/applyEdits";
        var body = await PostFormAsync(basePath, parameters, cancellationToken).ConfigureAwait(false);
        return DeserializeEditResponse(body);
    }

    /// <summary>Adds one or more features to the specified FeatureServer layer.</summary>
    public Task<FeatureServerEditResponse> AddFeaturesAsync(
        string serviceId,
        int layerId,
        IReadOnlyList<FeatureServerFeature> features,
        bool rollbackOnFailure = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        return ApplyEditsAsync(
            serviceId,
            layerId,
            new FeatureServerEditRequest
            {
                Adds = features,
                RollbackOnFailure = rollbackOnFailure
            },
            cancellationToken);
    }

    /// <summary>Updates one or more features in the specified FeatureServer layer.</summary>
    public Task<FeatureServerEditResponse> UpdateFeaturesAsync(
        string serviceId,
        int layerId,
        IReadOnlyList<FeatureServerFeature> features,
        bool rollbackOnFailure = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        return ApplyEditsAsync(
            serviceId,
            layerId,
            new FeatureServerEditRequest
            {
                Updates = features,
                RollbackOnFailure = rollbackOnFailure
            },
            cancellationToken);
    }

    /// <summary>Deletes one or more features by object ID from the specified FeatureServer layer.</summary>
    public Task<FeatureServerEditResponse> DeleteFeaturesAsync(
        string serviceId,
        int layerId,
        IReadOnlyList<long> objectIds,
        bool rollbackOnFailure = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(objectIds);
        return ApplyEditsAsync(
            serviceId,
            layerId,
            new FeatureServerEditRequest
            {
                Deletes = objectIds,
                RollbackOnFailure = rollbackOnFailure
            },
            cancellationToken);
    }

    private static List<(string Key, string? Value)> BuildEditParams(FeatureServerEditRequest request)
    {
        var parameters = new List<(string Key, string? Value)>
        {
            ("f", "json"),
            ("rollbackOnFailure", request.RollbackOnFailure ? "true" : "false"),
        };

        if (request.ForceWrite)
        {
            parameters.Add(("forceWrite", "true"));
        }

        if (request.UseGlobalIds)
        {
            parameters.Add(("useGlobalIds", "true"));
        }

        if (request.Adds is { Count: > 0 })
        {
            parameters.Add(("adds", SerializeFeatures(request.Adds)));
        }

        if (request.Updates is { Count: > 0 })
        {
            parameters.Add(("updates", SerializeFeatures(request.Updates)));
        }

        if (request.Deletes is { Count: > 0 })
        {
            parameters.Add(("deletes", string.Join(",", request.Deletes)));
        }

        return parameters;
    }

    private static string SerializeFeatures(IReadOnlyList<FeatureServerFeature> features)
    {
        return JsonSerializer.Serialize(
            features.ToArray(),
            FeatureServerJsonContext.Default.FeatureServerFeatureArray);
    }

    private static void EnsureHasEdits(FeatureServerEditRequest request)
    {
        if (request.Adds is { Count: > 0 } ||
            request.Updates is { Count: > 0 } ||
            request.Deletes is { Count: > 0 })
        {
            return;
        }

        throw new ArgumentException("At least one add, update, or delete edit is required.", nameof(request));
    }
}
