// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Grpc.Core;
using Honua.Sdk.Geometry;
using Honua.Sdk.Grpc.Conversion;

namespace Honua.Sdk.Grpc;

public sealed partial class HonuaGrpcClient
{
    private sealed record LayerFeatureEdits(
        string ServiceId, int LayerId, IReadOnlyList<Models.Feature>? Adds, IReadOnlyList<Models.Feature>? Updates);

    private async Task<Models.ApplyEditsRequest> ToLayerSpatialReferenceAsync(
        Models.ApplyEditsRequest request, CancellationToken cancellationToken)
    {
        var edits = await ToLayerSpatialReferenceAsync(
            new LayerFeatureEdits(request.ServiceId, request.LayerId, request.Adds, request.Updates),
            cancellationToken).ConfigureAwait(false);
        return request with { Adds = edits.Adds, Updates = edits.Updates };
    }

    private async Task<Models.ApplyServiceEditsRequest> ToLayerSpatialReferenceAsync(
        Models.ApplyServiceEditsRequest request, CancellationToken cancellationToken)
    {
        var layers = new List<Models.ServiceLayerEdits>(request.Edits.Count);
        foreach (var layerEdits in request.Edits)
        {
            var edits = await ToLayerSpatialReferenceAsync(
                new LayerFeatureEdits(request.ServiceId, layerEdits.LayerId, layerEdits.Adds, layerEdits.Updates),
                cancellationToken).ConfigureAwait(false);
            layers.Add(layerEdits with { Adds = edits.Adds, Updates = edits.Updates });
        }

        return request with { Edits = layers };
    }

    // The layer CRS is read for every edit that declares one: a service layer index can be reused
    // by a layer with another CRS, so a cached answer could store coordinates in the wrong CRS.
    private async Task<LayerFeatureEdits> ToLayerSpatialReferenceAsync(
        LayerFeatureEdits edits, CancellationToken cancellationToken)
    {
        if (!EditGeometryReprojection.DeclaresSpatialReference(edits.Adds) &&
            !EditGeometryReprojection.DeclaresSpatialReference(edits.Updates))
        {
            return edits;
        }

        var layer = await GetLayerSpatialReferenceAsync(edits, cancellationToken).ConfigureAwait(false);
        return edits with
        {
            Adds = EditGeometryReprojection.ToLayerSpatialReference(edits.Adds, layer),
            Updates = EditGeometryReprojection.ToLayerSpatialReference(edits.Updates, layer),
        };
    }

    private async Task<LayerSpatialReference> GetLayerSpatialReferenceAsync(
        LayerFeatureEdits edits, CancellationToken cancellationToken)
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"{edits.ServiceId}/{edits.LayerId}");
        var spatialReference = await DescribeLayerSpatialReferenceAsync(edits, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                $"Layer {name} did not report its spatial reference, so edit geometries that declare a CRS cannot be " +
                "checked against it. Send geometries without a spatial reference, in the layer's CRS.");
        return new LayerSpatialReference(name, spatialReference);
    }

    private async Task<HonuaSpatialReference?> DescribeLayerSpatialReferenceAsync(
        LayerFeatureEdits edits, CancellationToken cancellationToken)
    {
        try
        {
            var response = await DescribeLayerAsync(
                new Models.DescribeLayerRequest { ServiceId = edits.ServiceId, LayerId = edits.LayerId },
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
