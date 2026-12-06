// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Globalization;
using Grpc.Core;
using Honua.Sdk.Geometry;
using Honua.Sdk.Grpc.Conversion;

namespace Honua.Sdk.Grpc;

public sealed partial class HonuaGrpcClient
{
    private readonly ConcurrentDictionary<(string ServiceId, int LayerId), LayerSpatialReference> _layerSpatialReferences = new();

    private async Task<Models.ApplyEditsRequest> ToLayerSpatialReferenceAsync(
        Models.ApplyEditsRequest request, CancellationToken cancellationToken)
    {
        if (!EditGeometryReprojection.DeclaresSpatialReference(request.Adds) &&
            !EditGeometryReprojection.DeclaresSpatialReference(request.Updates))
        {
            return request;
        }

        var layer = await GetLayerSpatialReferenceAsync((request.ServiceId, request.LayerId), cancellationToken).ConfigureAwait(false);
        return request with
        {
            Adds = EditGeometryReprojection.ToLayerSpatialReference(request.Adds, layer),
            Updates = EditGeometryReprojection.ToLayerSpatialReference(request.Updates, layer),
        };
    }

    private async Task<Models.ApplyServiceEditsRequest> ToLayerSpatialReferenceAsync(
        Models.ApplyServiceEditsRequest request, CancellationToken cancellationToken)
    {
        var edits = new List<Models.ServiceLayerEdits>(request.Edits.Count);
        foreach (var layerEdits in request.Edits)
        {
            edits.Add(await ToLayerSpatialReferenceAsync(request.ServiceId, layerEdits, cancellationToken).ConfigureAwait(false));
        }

        return request with { Edits = edits };
    }

    private async Task<Models.ServiceLayerEdits> ToLayerSpatialReferenceAsync(
        string serviceId, Models.ServiceLayerEdits layerEdits, CancellationToken cancellationToken)
    {
        if (!EditGeometryReprojection.DeclaresSpatialReference(layerEdits.Adds) &&
            !EditGeometryReprojection.DeclaresSpatialReference(layerEdits.Updates))
        {
            return layerEdits;
        }

        var layer = await GetLayerSpatialReferenceAsync((serviceId, layerEdits.LayerId), cancellationToken).ConfigureAwait(false);
        return layerEdits with
        {
            Adds = EditGeometryReprojection.ToLayerSpatialReference(layerEdits.Adds, layer),
            Updates = EditGeometryReprojection.ToLayerSpatialReference(layerEdits.Updates, layer),
        };
    }

    private async Task<LayerSpatialReference> GetLayerSpatialReferenceAsync(
        (string ServiceId, int LayerId) key, CancellationToken cancellationToken)
    {
        if (_layerSpatialReferences.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var name = string.Create(CultureInfo.InvariantCulture, $"{key.ServiceId}/{key.LayerId}");
        var layer = new LayerSpatialReference(
            name,
            await DescribeLayerSpatialReferenceAsync(key, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException(
                    $"Layer {name} did not report its spatial reference, so edit geometries that declare a CRS cannot be " +
                    "checked against it. Send geometries without a spatial reference, in the layer's CRS."));
        return _layerSpatialReferences.GetOrAdd(key, layer);
    }

    private async Task<HonuaSpatialReference?> DescribeLayerSpatialReferenceAsync(
        (string ServiceId, int LayerId) key, CancellationToken cancellationToken)
    {
        try
        {
            var response = await DescribeLayerAsync(
                new Models.DescribeLayerRequest { ServiceId = key.ServiceId, LayerId = key.LayerId },
                cancellationToken).ConfigureAwait(false);
            return response.Layer?.SpatialReference is { } spatialReference
                ? GrpcGeometryConverter.ReadSpatialReference(ProtoAdapter.ToProtoSpatialReference(spatialReference))
                : null;
        }
        catch (HonuaGrpcException exception) when (exception.StatusCode == StatusCode.Unimplemented)
        {
            return null;
        }
    }
}
