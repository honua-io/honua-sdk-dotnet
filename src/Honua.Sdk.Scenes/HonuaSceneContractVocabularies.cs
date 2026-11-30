// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Scenes;

/// <summary>Canonical serving-format wire values for Honua scene catalog discovery and resolution.</summary>
public static class HonuaSceneServingFormats
{
    /// <summary>OGC 3D Tiles serving representation (<c>3d-tiles</c>).</summary>
    public const string ThreeDTiles = "3d-tiles";

    /// <summary>Indexed 3D Scene Layer compatibility representation (<c>i3s</c>).</summary>
    public const string I3s = "i3s";

    /// <summary>Cloud Optimized Point Cloud serving representation (<c>copc</c>).</summary>
    public const string Copc = "copc";

    /// <summary>Quantized Mesh terrain representation (<c>quantized-mesh</c>).</summary>
    public const string QuantizedMesh = "quantized-mesh";

    /// <summary>Terrain-RGB raster elevation representation (<c>terrain-rgb</c>).</summary>
    public const string TerrainRgb = "terrain-rgb";
}

/// <summary>Canonical semantic content-kind wire values modeled independently of serving format.</summary>
public static class HonuaSceneContentKinds
{
    /// <summary>Explicit wire value for unclassified semantic provenance (<c>unclassified</c>).</summary>
    public const string Unclassified = "unclassified";

    /// <summary>3D mesh semantic content (<c>mesh</c>).</summary>
    public const string Mesh = "mesh";

    /// <summary>Building or CityGML semantic content (<c>buildings</c>).</summary>
    public const string Buildings = "buildings";

    /// <summary>Point cloud semantic content (<c>point-cloud</c>).</summary>
    public const string PointCloud = "point-cloud";

    /// <summary>Terrain surface semantic content (<c>terrain</c>).</summary>
    public const string Terrain = "terrain";

    /// <summary>3D vector feature semantic content (<c>vector-3d</c>).</summary>
    public const string Vector3D = "vector-3d";
}

/// <summary>Canonical endpoint-format wire values returned by scene resolution.</summary>
public static class HonuaSceneEndpointFormats
{
    /// <summary>OGC 3D Tiles endpoint format (<c>3d-tiles</c>).</summary>
    public const string ThreeDTiles = "3d-tiles";

    /// <summary>I3S SceneServer endpoint format (<c>i3s</c>).</summary>
    public const string I3s = "i3s";

    /// <summary>COPC HTTP byte-range endpoint format (<c>copc</c>).</summary>
    public const string Copc = "copc";

    /// <summary>Quantized Mesh terrain endpoint format (<c>quantized-mesh</c>).</summary>
    public const string QuantizedMesh = "quantized-mesh";
}

/// <summary>Supported contract versions for Honua scene access-session envelopes.</summary>
public static class HonuaSceneAccessSessionContractVersions
{
    /// <summary>Canonical v1 runtime scene access-envelope contract (<c>2026-08-v1</c>).</summary>
    public const string V202608V1 = "2026-08-v1";
}
