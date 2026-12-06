// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Grpc.Models;

/// <summary>Supported 3D tile payload encodings delivered by gRPC <c>TileService</c>.</summary>
public enum HonuaSceneTileContentType
{
    /// <summary>Unspecified or unrecognized tile content encoding.</summary>
    Unspecified = 0,

    /// <summary>Batched 3D Model (<c>b3dm</c>).</summary>
    B3dm = 1,

    /// <summary>Instanced 3D Model (<c>i3dm</c>).</summary>
    I3dm = 2,

    /// <summary>Point cloud (<c>pnts</c>).</summary>
    Pnts = 3,

    /// <summary>Binary glTF (<c>glb</c>).</summary>
    Glb = 4,
}

/// <summary>Bounding sphere describing a 3D tile node spatial volume.</summary>
public sealed record HonuaSceneSphereVolume
{
    /// <summary>Center X coordinate.</summary>
    public double CenterX { get; init; }

    /// <summary>Center Y coordinate.</summary>
    public double CenterY { get; init; }

    /// <summary>Center Z coordinate.</summary>
    public double CenterZ { get; init; }

    /// <summary>Sphere radius in meters.</summary>
    public double Radius { get; init; }
}

/// <summary>Spatial bounding volume of a 3D tile node (region, oriented box, or sphere).</summary>
public sealed record HonuaSceneTileBoundingVolume
{
    /// <summary>Geographic region in radians (west/south/east/north) plus height range in meters.</summary>
    public HonuaSceneExtent3D? Region { get; init; }

    /// <summary>Oriented bounding box expressed as 12 components (center plus three half-axes).</summary>
    public IReadOnlyList<double>? Box { get; init; }

    /// <summary>Bounding sphere volume.</summary>
    public HonuaSceneSphereVolume? Sphere { get; init; }
}

/// <summary>Metadata describing a single tile node within a scene tileset tree.</summary>
public sealed record HonuaSceneTileNode
{
    /// <summary>Stable node identifier within the scene tileset.</summary>
    public required string NodeId { get; init; }

    /// <summary>Optional bounding volume of the tile node.</summary>
    public HonuaSceneTileBoundingVolume? BoundingVolume { get; init; }

    /// <summary>Geometric error in meters used for level-of-detail selection.</summary>
    public double GeometricError { get; init; }

    /// <summary>Level of detail this node belongs to.</summary>
    public int Lod { get; init; }

    /// <summary>Child node identifiers, when present.</summary>
    public IReadOnlyList<string> ChildNodeIds { get; init; } = Array.Empty<string>();
}

/// <summary>3D tile payload and node metadata returned by gRPC <c>TileService</c>.</summary>
public sealed record HonuaSceneTile
{
    /// <summary>Node metadata including bounding volume, geometric error, and level of detail.</summary>
    public required HonuaSceneTileNode Node { get; init; }

    /// <summary>Payload encoding of <see cref="Content"/>.</summary>
    public HonuaSceneTileContentType ContentType { get; init; }

    /// <summary>Raw tile payload bytes.</summary>
    public ReadOnlyMemory<byte> Content { get; init; }
}

/// <summary>Filter parameters for progressive tile streaming over gRPC <c>TileService.StreamTiles</c>.</summary>
public sealed record HonuaSceneTileStreamRequest
{
    /// <summary>Optional 3D spatial extent to cover; null requests the full scene.</summary>
    public HonuaSceneExtent3D? Extent { get; init; }

    /// <summary>Minimum level of detail to deliver.</summary>
    public int MinLod { get; init; }

    /// <summary>Maximum level of detail to deliver; zero requests all available levels.</summary>
    public int MaxLod { get; init; }

    /// <summary>Maximum geometric error in meters for LOD selection; zero uses the server default.</summary>
    public double MaxGeometricError { get; init; }
}
