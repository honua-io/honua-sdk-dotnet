// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.GeoServices.FeatureServer.Conversion;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.GeoServices.FeatureServer;

public sealed partial class HonuaFeatureServerClient
{
    /// <summary>Applies add, update, and delete edits to the specified FeatureServer layer, and sends them again after a transient failure only when the request has an idempotency key.</summary>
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
        using var message = CreateFormPost(basePath, parameters);
        if (request.IdempotencyKey is { } key)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(key, nameof(request));
            message.Headers.Add(GeoServicesRetryPolicy.IdempotencyKeyHeader, key);
        }

        var body = await SendForStringAsync(message, cancellationToken).ConfigureAwait(false);
        return DeserializeEditResponse(body);
    }

    private static List<(string Key, string? Value)> BuildEditParams(FeatureServerEditRequest request)
    {
        var parameters = new List<(string Key, string? Value)>
        {
            ("f", "json"),
            ("rollbackOnFailure", request.RollbackOnFailure ? "true" : "false"),
        };

        AddVersion(parameters, request.GdbVersion);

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
            features.Select(WithGeoServicesGeometry).ToArray(),
            FeatureServerJsonContext.Default.FeatureServerFeatureArray);
    }

    private static FeatureServerFeature WithGeoServicesGeometry(FeatureServerFeature feature) => new()
    {
        Attributes = feature.Attributes,
        Geometry = RequestConverters.ProjectGeometryForFeatureServer(feature.Geometry),
    };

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
