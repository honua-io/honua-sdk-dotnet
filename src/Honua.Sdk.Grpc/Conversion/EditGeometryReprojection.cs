// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Geometry;

namespace Honua.Sdk.Grpc.Conversion;

// The ApplyEdits messages carry no spatial reference, so the server stores edit coordinates in the
// layer's CRS; geometries declaring another CRS are reprojected into it before they are sent.
internal static class EditGeometryReprojection
{
    private static readonly HonuaFeatureReprojector Reprojector = new();

    public static bool DeclaresSpatialReference(IReadOnlyList<Models.Feature>? features)
        => features?.Any(feature => DeclaredSpatialReference(feature) is not null) ?? false;

    public static IReadOnlyList<Models.Feature>? ToLayerSpatialReference(
        IReadOnlyList<Models.Feature>? features, LayerSpatialReference layer)
        => features?.Select(feature => ToLayerSpatialReference(feature, layer)).ToList();

    private static Models.Feature ToLayerSpatialReference(Models.Feature feature, LayerSpatialReference layer)
    {
        var declared = DeclaredSpatialReference(feature);
        if (declared is null || AreSameCrs(declared, layer.SpatialReference))
        {
            return feature;
        }

        return new Models.Feature
        {
            Id = feature.Id,
            GlobalId = feature.GlobalId,
            Attributes = feature.Attributes,
            NtsGeometry = Reproject(feature.ToGeometry()!, declared, layer),
        };
    }

    private static NetTopologySuite.Geometries.Geometry Reproject(
        NetTopologySuite.Geometries.Geometry geometry, HonuaSpatialReference declared, LayerSpatialReference layer)
    {
        var target = ToCatalogCode(layer.SpatialReference);
        try
        {
            var projected = Reprojector.Reproject(geometry, ToCatalogCode(declared), target);
            projected.SRID = target.Wkid ?? 0;
            return projected;
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException(
                $"Edit geometry is in {declared.Identifier}, but layer {layer.Name} stores {layer.SpatialReference.Identifier} " +
                "and the SDK cannot reproject between them. Send the geometry in the layer's CRS.",
                exception);
        }
    }

    // GeoServices spatial references often carry an alias WKID (102100) beside the EPSG code (3857) the projection catalog knows.
    private static HonuaSpatialReference ToCatalogCode(HonuaSpatialReference spatialReference)
        => string.IsNullOrWhiteSpace(spatialReference.Wkt) && spatialReference.LatestWkid is { } latestWkid && latestWkid != spatialReference.Wkid
            ? HonuaSpatialReference.FromWkid(latestWkid)
            : spatialReference;

    // An explicit GeoServices spatialReference (Feature.WithGeometry records the caller's) wins over the NTS SRID.
    private static HonuaSpatialReference? DeclaredSpatialReference(Models.Feature feature)
    {
        var explicitSpatialReference = feature.Geometry is null
            ? null
            : GrpcGeometryConverter.ReadSpatialReference(ProtoAdapter.TryGetSpatialReference(feature.Geometry));
        return explicitSpatialReference
            ?? (feature.NtsGeometry is { SRID: > 0 } ntsGeometry ? HonuaSpatialReference.FromWkid(ntsGeometry.SRID) : null);
    }

    private static bool AreSameCrs(HonuaSpatialReference declared, HonuaSpatialReference layer)
    {
        int?[] declaredCodes = [declared.Wkid, declared.LatestWkid];
        int?[] layerCodes = [layer.Wkid, layer.LatestWkid];
        return declaredCodes.Any(code => code is not null && layerCodes.Contains(code))
            || HonuaFeatureReprojector.AreEquivalent(declared, layer);
    }
}

internal sealed record LayerSpatialReference(string Name, HonuaSpatialReference SpatialReference);
