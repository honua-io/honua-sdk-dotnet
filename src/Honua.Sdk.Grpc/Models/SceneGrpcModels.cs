// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Scenes;

namespace Honua.Sdk.Grpc.Models;

/// <summary>3D bounding box expressed as a horizontal extent plus vertical height range in meters.</summary>
public sealed record HonuaSceneExtent3D
{
    /// <summary>Minimum X coordinate of the horizontal extent.</summary>
    public double MinX { get; init; }

    /// <summary>Minimum Y coordinate of the horizontal extent.</summary>
    public double MinY { get; init; }

    /// <summary>Maximum X coordinate of the horizontal extent.</summary>
    public double MaxX { get; init; }

    /// <summary>Maximum Y coordinate of the horizontal extent.</summary>
    public double MaxY { get; init; }

    /// <summary>Minimum height in meters above the reference surface.</summary>
    public double MinHeight { get; init; }

    /// <summary>Maximum height in meters above the reference surface.</summary>
    public double MaxHeight { get; init; }

    /// <summary>Optional spatial reference well-known identifier (for example 4326).</summary>
    public int? SpatialReferenceWkid { get; init; }
}

/// <summary>Filter and pagination options for gRPC <c>SceneService.ListScenes</c>.</summary>
public sealed record HonuaSceneGrpcListRequest
{
    /// <summary>Optional 3D spatial extent filter; scenes intersecting this extent are returned.</summary>
    public HonuaSceneExtent3D? Extent { get; init; }

    /// <summary>Maximum number of catalog entries to return; null or zero uses the server default.</summary>
    public int? PageSize { get; init; }

    /// <summary>Opaque continuation token from a previous <see cref="HonuaSceneGrpcListResponse"/>.</summary>
    public string? PageToken { get; init; }
}

/// <summary>Credential-free scene discovery metadata returned by gRPC <c>SceneService</c>.</summary>
public sealed record HonuaSceneGrpcMetadata
{
    /// <summary>Stable scene identifier.</summary>
    public required string Id { get; init; }

    /// <summary>Human-readable scene display title.</summary>
    public required string Name { get; init; }

    /// <summary>Optional scene description.</summary>
    public string? Description { get; init; }

    /// <summary>Canonical persisted serving format modeled independently of content kind.</summary>
    public string? ServingFormat { get; init; }

    /// <summary>Canonical semantic content kind, including explicit <c>unclassified</c>.</summary>
    public string? ContentKind { get; init; }

    /// <summary>Optional 3D spatial extent advertised for the scene.</summary>
    public HonuaSceneExtent3D? Extent { get; init; }

    /// <summary>Optional edition required to access the scene.</summary>
    public string? Edition { get; init; }

    /// <summary>Capability identifiers advertised for the scene.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = Array.Empty<string>();

    /// <summary>Scene-level authentication requirement (never carries credentials).</summary>
    public HonuaSceneAuthRequirements Auth { get; init; } = HonuaSceneAuthRequirements.None;

    /// <summary>Stable credential-free navigational links advertised for the scene.</summary>
    public IReadOnlyList<HonuaSceneLink> Links { get; init; } = Array.Empty<HonuaSceneLink>();
}

/// <summary>Paged scene catalog response returned by gRPC <c>SceneService.ListScenes</c>.</summary>
public sealed record HonuaSceneGrpcListResponse
{
    /// <summary>Scene metadata entries returned for the current page.</summary>
    public IReadOnlyList<HonuaSceneGrpcMetadata> Scenes { get; init; } = Array.Empty<HonuaSceneGrpcMetadata>();

    /// <summary>Opaque continuation token for the next page, or null when no further pages remain.</summary>
    public string? NextPageToken { get; init; }
}

/// <summary>Discriminates the delivery transport advertised on a gRPC resolved scene endpoint.</summary>
public enum HonuaSceneGrpcDeliveryKind
{
    /// <summary>No delivery transport specified.</summary>
    None = 0,

    /// <summary>HTTP asset delivery with optional protected access-session acquisition affordance.</summary>
    Http = 1,

    /// <summary>Typed gRPC <c>geospatial.v1.TileService</c> delivery.</summary>
    GrpcTile = 2,
}

/// <summary>Identifies the RPC streaming shape of an advertised gRPC scene operation.</summary>
public enum HonuaSceneGrpcCallShape
{
    /// <summary>No RPC call shape specified.</summary>
    None = 0,

    /// <summary>Single request, single response unary RPC.</summary>
    Unary = 1,

    /// <summary>Single request, server-streaming response RPC.</summary>
    ServerStreaming = 2,
}

/// <summary>Describes a callable RPC method advertised on a resolved gRPC delivery transport.</summary>
public sealed record HonuaSceneGrpcOperation
{
    /// <summary>Fully qualified gRPC method name (for example <c>geospatial.v1.TileService/GetTile</c>).</summary>
    public required string FullMethodName { get; init; }

    /// <summary>RPC call shape (unary or server-streaming).</summary>
    public required HonuaSceneGrpcCallShape CallShape { get; init; }
}

/// <summary>Credential-free HTTP asset delivery advertised by gRPC <c>SceneService.ResolveScene</c>.</summary>
public sealed record HonuaSceneGrpcHttpDelivery
{
    /// <summary>Absolute credential-free endpoint URL.</summary>
    public required Uri Url { get; init; }

    /// <summary>Credential-free access-session acquisition affordance when this HTTP delivery is protected.</summary>
    public HonuaSceneAccessSessionAffordance? AccessSession { get; init; }
}

/// <summary>Credential-free gRPC <c>TileService</c> delivery advertised by <c>SceneService.ResolveScene</c>.</summary>
public sealed record HonuaSceneGrpcTileDelivery
{
    /// <summary>Absolute credential-free public target URI selecting host and port.</summary>
    public required Uri TargetUri { get; init; }

    /// <summary>Explicit gRPC authority (<c>host[:port]</c>) for the delivery channel.</summary>
    public required string Authority { get; init; }

    /// <summary>Closed wire transport profile (<see cref="HonuaGrpcTransport.Native"/> or <see cref="HonuaGrpcTransport.GrpcWeb"/>).</summary>
    public required HonuaGrpcTransport TransportProfile { get; init; }

    /// <summary>Indicates whether TLS is required when opening the delivery channel.</summary>
    public required bool TlsRequired { get; init; }

    /// <summary>Fully qualified gRPC service name (canonically <c>geospatial.v1.TileService</c>).</summary>
    public required string ServiceName { get; init; }

    /// <summary>Resolved stable scene identifier bound to tile requests on this delivery.</summary>
    public required string SceneId { get; init; }

    /// <summary>Advertised unary tile fetch operation (<c>geospatial.v1.TileService/GetTile</c>).</summary>
    public required HonuaSceneGrpcOperation GetTile { get; init; }

    /// <summary>Advertised server-streaming tile fetch operation (<c>geospatial.v1.TileService/StreamTiles</c>).</summary>
    public required HonuaSceneGrpcOperation StreamTiles { get; init; }
}

/// <summary>Canonical, credential-free runtime endpoint returned by gRPC <c>SceneService.ResolveScene</c>.</summary>
public sealed record HonuaSceneGrpcResolvedEndpoint
{
    /// <summary>Stable identifier for this resolved endpoint within the resolution.</summary>
    public required string EndpointId { get; init; }

    /// <summary>Canonical serving projection format (for example <c>3d-tiles</c>, <c>i3s</c>, <c>quantized-mesh</c>, or <c>copc</c>).</summary>
    public required string EndpointFormat { get; init; }

    /// <summary>Optional media type of the resolved endpoint representation.</summary>
    public string? MediaType { get; init; }

    /// <summary>Endpoint-level authentication requirement (never carries credentials).</summary>
    public HonuaSceneAuthRequirements Auth { get; init; } = HonuaSceneAuthRequirements.None;

    /// <summary>Stable credential-free navigational links associated with this endpoint.</summary>
    public IReadOnlyList<HonuaSceneLink> Links { get; init; } = Array.Empty<HonuaSceneLink>();

    /// <summary>Discriminated delivery transport kind for this endpoint.</summary>
    public required HonuaSceneGrpcDeliveryKind DeliveryKind { get; init; }

    /// <summary>HTTP asset delivery details when <see cref="DeliveryKind"/> is <see cref="HonuaSceneGrpcDeliveryKind.Http"/>.</summary>
    public HonuaSceneGrpcHttpDelivery? Http { get; init; }

    /// <summary>gRPC <c>TileService</c> delivery details when <see cref="DeliveryKind"/> is <see cref="HonuaSceneGrpcDeliveryKind.GrpcTile"/>.</summary>
    public HonuaSceneGrpcTileDelivery? GrpcTile { get; init; }
}

/// <summary>Canonical, credential-free runtime scene resolution returned by gRPC <c>SceneService.ResolveScene</c>.</summary>
public sealed record HonuaSceneGrpcResolution
{
    /// <summary>Stable scene identifier.</summary>
    public required string SceneId { get; init; }

    /// <summary>Canonical persisted serving format modeled independently of content kind.</summary>
    public string? ServingFormat { get; init; }

    /// <summary>Canonical semantic content kind, including explicit <c>unclassified</c>.</summary>
    public string? ContentKind { get; init; }

    /// <summary>Server-authorized resolved endpoints; sole runtime selection authority.</summary>
    public IReadOnlyList<HonuaSceneGrpcResolvedEndpoint> Endpoints { get; init; } = Array.Empty<HonuaSceneGrpcResolvedEndpoint>();

    /// <summary>Capabilities advertised for the resolved scene.</summary>
    public IReadOnlyList<string> Capabilities { get; init; } = Array.Empty<string>();

    /// <summary>Scene-level authentication requirement (never carries credentials).</summary>
    public HonuaSceneAuthRequirements Auth { get; init; } = HonuaSceneAuthRequirements.None;

    /// <summary>Stable credential-free navigational links returned with the resolution.</summary>
    public IReadOnlyList<HonuaSceneLink> Links { get; init; } = Array.Empty<HonuaSceneLink>();

    /// <summary>Selects the first resolved gRPC <c>TileService</c> endpoint matching an optional endpoint format and transport profile.</summary>
    public HonuaSceneGrpcResolvedEndpoint? SelectGrpcTileEndpoint(
        string? endpointFormat = null,
        HonuaGrpcTransport? transportProfile = null)
    {
        foreach (var endpoint in Endpoints)
        {
            if (endpoint.DeliveryKind != HonuaSceneGrpcDeliveryKind.GrpcTile || endpoint.GrpcTile is null)
            {
                continue;
            }

            if (endpointFormat is not null &&
                !string.Equals(endpoint.EndpointFormat, endpointFormat, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (transportProfile is not null && endpoint.GrpcTile.TransportProfile != transportProfile.Value)
            {
                continue;
            }

            return endpoint;
        }

        return null;
    }

    /// <summary>Selects the first resolved HTTP asset endpoint matching the requested endpoint format.</summary>
    public HonuaSceneGrpcResolvedEndpoint? SelectHttpEndpoint(string endpointFormat)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(endpointFormat);
        foreach (var endpoint in Endpoints)
        {
            if (endpoint.DeliveryKind == HonuaSceneGrpcDeliveryKind.Http &&
                endpoint.Http is not null &&
                string.Equals(endpoint.EndpointFormat, endpointFormat, StringComparison.OrdinalIgnoreCase))
            {
                return endpoint;
            }
        }

        return null;
    }

    /// <summary>Projects the resolved HTTP endpoints into a canonical <see cref="HonuaSceneCatalogResolution"/> for HTTP asset sessions.</summary>
    public HonuaSceneCatalogResolution ToCatalogResolution()
    {
        var httpEndpoints = Endpoints
            .Where(static endpoint => endpoint.DeliveryKind == HonuaSceneGrpcDeliveryKind.Http && endpoint.Http is not null)
            .Select(static endpoint => new HonuaSceneResolvedEndpoint
            {
                Kind = endpoint.EndpointFormat,
                EndpointFormat = endpoint.EndpointFormat,
                Url = endpoint.Http!.Url,
                MediaType = endpoint.MediaType,
                RequiresAuthentication = endpoint.Auth.RequiresAuthentication,
                AccessSession = endpoint.Http.AccessSession,
            })
            .ToArray();

        return new HonuaSceneCatalogResolution
        {
            SceneId = SceneId,
            ServingFormat = ServingFormat,
            ContentKind = ContentKind,
            Endpoints = httpEndpoints,
            Capabilities = Capabilities,
            Auth = Auth,
        };
    }
}
