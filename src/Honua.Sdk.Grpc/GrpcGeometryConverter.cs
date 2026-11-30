// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Geometry;
using NetTopologySuite.Geometries;
using LegacyConverter = Honua.Sdk.Geometry.GrpcGeometryConverter;
using LegacyEncoding = Honua.Sdk.Geometry.HonuaGrpcCoordinateEncoding;
using LegacyReadOptions = Honua.Sdk.Geometry.HonuaGrpcGeometryReadOptions;
using LegacyWriteOptions = Honua.Sdk.Geometry.HonuaGrpcGeometryWriteOptions;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc;

/// <summary>Converts between Geospatial gRPC geometry messages and NetTopologySuite geometries.</summary>
public static class GrpcGeometryConverter
{
    /// <summary>Reads a Geospatial gRPC geometry message.</summary>
    public static NetTopologySuite.Geometries.Geometry ReadGeometry(
        Proto.Geometry geometry,
        HonuaSpatialReference? spatialReference = null,
        GeometryFactory? geometryFactory = null)
    {
#pragma warning disable CS0618 // Delegates to legacy codec during 5.x to keep one implementation until 6.0.0 moves it here.
        return LegacyConverter.ReadGeometry(geometry, spatialReference, geometryFactory);
#pragma warning restore CS0618
    }

    /// <summary>Reads a Geospatial gRPC geometry message using the specified decoding options.</summary>
    public static NetTopologySuite.Geometries.Geometry ReadGeometry(
        Proto.Geometry geometry,
        HonuaGrpcGeometryReadOptions options)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(options);

#pragma warning disable CS0618 // Delegates to legacy codec during 5.x to keep one implementation until 6.0.0 moves it here.
        return LegacyConverter.ReadGeometry(
            geometry,
            new LegacyReadOptions
            {
                SpatialReference = options.SpatialReference,
                GeometryFactory = options.GeometryFactory,
                CoordinateTransform = options.CoordinateTransform,
            });
#pragma warning restore CS0618
    }

    /// <summary>Writes a NetTopologySuite geometry as a Geospatial gRPC geometry message.</summary>
    public static Proto.Geometry WriteGeometry(NetTopologySuite.Geometries.Geometry geometry)
    {
#pragma warning disable CS0618 // Delegates to legacy codec during 5.x to keep one implementation until 6.0.0 moves it here.
        return LegacyConverter.WriteGeometry(geometry);
#pragma warning restore CS0618
    }

    /// <summary>Writes a NetTopologySuite geometry as a Geospatial gRPC geometry message using the specified encoding options.</summary>
    public static Proto.Geometry WriteGeometry(
        NetTopologySuite.Geometries.Geometry geometry,
        HonuaGrpcGeometryWriteOptions options)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(options);

#pragma warning disable CS0618 // Delegates to legacy codec during 5.x to keep one implementation until 6.0.0 moves it here.
        return LegacyConverter.WriteGeometry(
            geometry,
            new LegacyWriteOptions
            {
                CoordinateEncoding = (LegacyEncoding)options.CoordinateEncoding,
                CoordinateTransform = options.CoordinateTransform,
            });
#pragma warning restore CS0618
    }

    /// <summary>Reads a Geospatial gRPC spatial reference message, returning null when empty.</summary>
    public static HonuaSpatialReference? ReadSpatialReference(Proto.SpatialReference? spatialReference)
    {
#pragma warning disable CS0618 // Delegates to legacy codec during 5.x to keep one implementation until 6.0.0 moves it here.
        return LegacyConverter.ReadSpatialReference(spatialReference);
#pragma warning restore CS0618
    }

    /// <summary>Writes a spatial reference as a Geospatial gRPC spatial reference message.</summary>
    public static Proto.SpatialReference? WriteSpatialReference(HonuaSpatialReference? spatialReference)
    {
#pragma warning disable CS0618 // Delegates to legacy codec during 5.x to keep one implementation until 6.0.0 moves it here.
        return LegacyConverter.WriteSpatialReference(spatialReference);
#pragma warning restore CS0618
    }
}
