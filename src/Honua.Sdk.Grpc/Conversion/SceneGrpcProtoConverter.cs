// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Grpc.Models;
using Honua.Sdk.Scenes;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Conversion;

internal static class SceneGrpcProtoConverter
{
    public static Proto.ListScenesRequest ToProtoListRequest(HonuaSceneGrpcListRequest? request)
    {
        var proto = new Proto.ListScenesRequest();
        if (request is null)
        {
            return proto;
        }

        if (request.Extent is not null)
        {
            proto.Extent = ToProtoExtent3D(request.Extent);
        }

        if (request.PageSize is > 0)
        {
            proto.PageSize = request.PageSize.Value;
        }

        if (!string.IsNullOrWhiteSpace(request.PageToken))
        {
            proto.PageToken = request.PageToken;
        }

        return proto;
    }

    public static HonuaSceneGrpcListResponse FromProtoListResponse(Proto.ListScenesResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        return new HonuaSceneGrpcListResponse
        {
            Scenes = response.Scenes.Select(FromProtoMetadata).ToArray(),
            NextPageToken = string.IsNullOrWhiteSpace(response.NextPageToken) ? null : response.NextPageToken,
        };
    }

    public static HonuaSceneGrpcMetadata FromProtoMetadata(Proto.SceneMetadata metadata)
    {
        ArgumentNullException.ThrowIfNull(metadata);
        if (string.IsNullOrWhiteSpace(metadata.SceneId))
        {
            throw SceneGrpcDeliveryValidator.InvalidContract("Scene metadata is missing scene_id.");
        }

        return new HonuaSceneGrpcMetadata
        {
            Id = metadata.SceneId,
            Name = string.IsNullOrWhiteSpace(metadata.Title) ? metadata.SceneId : metadata.Title,
            Description = NullIfWhiteSpace(metadata.Description),
            ServingFormat = FromProtoServingFormat(metadata.ServingFormat),
            ContentKind = FromProtoContentKind(metadata.ContentKind),
            Extent = FromProtoExtent3D(metadata.Extent),
            Edition = NullIfWhiteSpace(metadata.Edition),
            Capabilities = metadata.Capabilities.Where(static c => !string.IsNullOrWhiteSpace(c)).ToArray(),
            Auth = FromProtoAuth(metadata.Auth),
            Links = metadata.Links.Select(FromProtoLink).ToArray(),
        };
    }

    public static HonuaSceneGrpcResolution FromProtoResolution(Proto.ResolveSceneResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (string.IsNullOrWhiteSpace(response.SceneId))
        {
            throw SceneGrpcDeliveryValidator.InvalidContract("Scene resolution is missing scene_id.");
        }

        var sceneId = response.SceneId;
        return new HonuaSceneGrpcResolution
        {
            SceneId = sceneId,
            ServingFormat = FromProtoServingFormat(response.ServingFormat),
            ContentKind = FromProtoContentKind(response.ContentKind),
            Endpoints = response.Endpoints.Select(endpoint => FromProtoResolvedEndpoint(endpoint, sceneId)).ToArray(),
            Capabilities = response.Capabilities.Where(static c => !string.IsNullOrWhiteSpace(c)).ToArray(),
            Auth = FromProtoAuth(response.Auth),
            Links = response.Links.Select(FromProtoLink).ToArray(),
        };
    }

    public static Proto.StreamTilesRequest ToProtoStreamTilesRequest(string sceneId, HonuaSceneTileStreamRequest? request)
    {
        var proto = new Proto.StreamTilesRequest { SceneId = sceneId };
        if (request is null)
        {
            return proto;
        }

        if (request.Extent is not null)
        {
            proto.Extent = ToProtoExtent3D(request.Extent);
        }

        proto.MinLod = request.MinLod;
        proto.MaxLod = request.MaxLod;
        proto.MaxGeometricError = request.MaxGeometricError;
        return proto;
    }

    public static HonuaSceneTile FromProtoTile(Proto.Tile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        if (tile.Node is null || string.IsNullOrWhiteSpace(tile.Node.NodeId))
        {
            throw SceneGrpcDeliveryValidator.InvalidContract("Tile payload is missing node metadata or node_id.");
        }

        return new HonuaSceneTile
        {
            Node = new HonuaSceneTileNode
            {
                NodeId = tile.Node.NodeId,
                BoundingVolume = FromProtoBoundingVolume(tile.Node.BoundingVolume),
                GeometricError = tile.Node.GeometricError,
                Lod = tile.Node.Lod,
                ChildNodeIds = tile.Node.ChildNodeIds.ToArray(),
            },
            ContentType = FromProtoTileContentType(tile.ContentType),
            Content = tile.Content.Memory,
        };
    }

    private static HonuaSceneGrpcResolvedEndpoint FromProtoResolvedEndpoint(
        Proto.ResolvedSceneEndpoint endpoint,
        string resolvedSceneId)
    {
        var endpointFormat = FromProtoEndpointFormat(endpoint.EndpointFormat)
            ?? throw SceneGrpcDeliveryValidator.InvalidContract("Resolved scene endpoint has an unspecified endpoint_format.");

        var endpointId = NullIfWhiteSpace(endpoint.EndpointId)
            ?? throw SceneGrpcDeliveryValidator.InvalidContract("Resolved scene endpoint is missing endpoint_id.");

        var auth = FromProtoAuth(endpoint.Auth);
        var links = endpoint.Links.Select(FromProtoLink).ToArray();

        return endpoint.DeliveryCase switch
        {
            Proto.ResolvedSceneEndpoint.DeliveryOneofCase.Http => new HonuaSceneGrpcResolvedEndpoint
            {
                EndpointId = endpointId,
                EndpointFormat = endpointFormat,
                MediaType = NullIfWhiteSpace(endpoint.MediaType),
                Auth = auth,
                Links = links,
                DeliveryKind = HonuaSceneGrpcDeliveryKind.Http,
                Http = FromProtoHttpDelivery(endpoint.Http),
            },
            Proto.ResolvedSceneEndpoint.DeliveryOneofCase.GrpcTile => new HonuaSceneGrpcResolvedEndpoint
            {
                EndpointId = endpointId,
                EndpointFormat = endpointFormat,
                MediaType = NullIfWhiteSpace(endpoint.MediaType),
                Auth = auth,
                Links = links,
                DeliveryKind = HonuaSceneGrpcDeliveryKind.GrpcTile,
                GrpcTile = FromProtoGrpcTileDelivery(endpoint.GrpcTile, resolvedSceneId),
            },
            _ => throw SceneGrpcDeliveryValidator.InvalidContract(
                $"Resolved scene endpoint '{endpointId}' is missing a supported delivery transport."),
        };
    }

    private static HonuaSceneGrpcHttpDelivery FromProtoHttpDelivery(Proto.SceneHttpDelivery delivery)
    {
        var url = SceneGrpcDeliveryValidator.RequireAbsoluteCredentialFreeHttpUri(delivery.Url, "http.url");
        HonuaSceneAccessSessionAffordance? affordance = null;
        if (delivery.AccessSession is not null)
        {
            var href = SceneGrpcDeliveryValidator.RequireAbsoluteCredentialFreeHttpUri(
                delivery.AccessSession.Href,
                "http.access_session.href");
            var method = NullIfWhiteSpace(delivery.AccessSession.Method)
                ?? throw SceneGrpcDeliveryValidator.InvalidContract("HTTP access_session affordance is missing method.");
            if (!HonuaSceneUriSecurity.IsValidHttpToken(method))
            {
                throw SceneGrpcDeliveryValidator.InvalidContract("HTTP access_session affordance method is not a valid HTTP token.");
            }

            affordance = new HonuaSceneAccessSessionAffordance
            {
                Href = href,
                Method = method.ToUpperInvariant(),
            };
        }

        return new HonuaSceneGrpcHttpDelivery
        {
            Url = url,
            AccessSession = affordance,
        };
    }

    private static HonuaSceneGrpcTileDelivery FromProtoGrpcTileDelivery(
        Proto.SceneGrpcTileDelivery delivery,
        string resolvedSceneId)
    {
        var targetUri = SceneGrpcDeliveryValidator.ValidateProtoTileTarget(delivery);

        var profile = delivery.TransportProfile switch
        {
            Proto.SceneGrpcTransportProfile.Grpc => HonuaGrpcTransport.Native,
            Proto.SceneGrpcTransportProfile.GrpcWeb => HonuaGrpcTransport.GrpcWeb,
            _ => throw SceneGrpcDeliveryValidator.InvalidContract(
                "Scene gRPC tile delivery has an unsupported transport_profile."),
        };

        var boundSceneId = NullIfWhiteSpace(delivery.SceneId)
            ?? throw SceneGrpcDeliveryValidator.InvalidContract("Scene gRPC tile delivery is missing scene_id.");
        if (!string.Equals(boundSceneId, resolvedSceneId, StringComparison.Ordinal))
        {
            throw SceneGrpcDeliveryValidator.InvalidContract(
                $"Scene gRPC tile delivery scene_id '{boundSceneId}' does not match resolved scene '{resolvedSceneId}'.");
        }

        var result = new HonuaSceneGrpcTileDelivery
        {
            TargetUri = targetUri,
            Authority = delivery.Authority.Trim(),
            TransportProfile = profile,
            TlsRequired = delivery.TlsRequired,
            ServiceName = delivery.ServiceName?.Trim() ?? string.Empty,
            SceneId = boundSceneId,
            GetTile = FromProtoOperation(delivery.GetTile),
            StreamTiles = FromProtoOperation(delivery.StreamTiles),
        };
        SceneGrpcDeliveryValidator.ValidateTileDelivery(result);
        return result;
    }

    private static HonuaSceneGrpcOperation FromProtoOperation(Proto.SceneGrpcOperation? operation)
    {
        if (operation is null)
        {
            throw SceneGrpcDeliveryValidator.InvalidContract("Scene gRPC tile delivery is missing a required operation descriptor.");
        }

        var callShape = operation.CallShape switch
        {
            Proto.SceneGrpcCallShape.Unary => HonuaSceneGrpcCallShape.Unary,
            Proto.SceneGrpcCallShape.ServerStreaming => HonuaSceneGrpcCallShape.ServerStreaming,
            _ => throw SceneGrpcDeliveryValidator.InvalidContract("Scene gRPC operation has an unspecified call_shape."),
        };

        return new HonuaSceneGrpcOperation
        {
            FullMethodName = operation.FullMethodName?.Trim() ?? string.Empty,
            CallShape = callShape,
        };
    }

    private static HonuaSceneAuthRequirements FromProtoAuth(Proto.SceneAuthRequirement? auth)
    {
        if (auth is null)
        {
            return HonuaSceneAuthRequirements.None;
        }

        return new HonuaSceneAuthRequirements
        {
            RequiresAuthentication = auth.RequiresAuthentication,
            Schemes = auth.Schemes.Where(static s => !string.IsNullOrWhiteSpace(s)).ToArray(),
        };
    }

    private static HonuaSceneLink FromProtoLink(Proto.SceneLink link)
    {
        var rel = NullIfWhiteSpace(link.Rel)
            ?? throw SceneGrpcDeliveryValidator.InvalidContract("Scene link is missing rel.");
        var href = SceneGrpcDeliveryValidator.RequireAbsoluteCredentialFreeHttpUri(link.Href, "links.href");
        return new HonuaSceneLink
        {
            Rel = rel,
            Href = href,
            Type = NullIfWhiteSpace(link.MediaType),
            Title = NullIfWhiteSpace(link.Title),
        };
    }

    private static Proto.Extent3D ToProtoExtent3D(HonuaSceneExtent3D extent)
    {
        var horizontal = new Proto.Extent { Xmin = extent.MinX, Ymin = extent.MinY, Xmax = extent.MaxX, Ymax = extent.MaxY };
        if (extent.SpatialReferenceWkid is int wkid)
        {
            horizontal.SpatialReference = new Proto.SpatialReference { Wkid = wkid };
        }

        return new Proto.Extent3D { Extent = horizontal, MinHeight = extent.MinHeight, MaxHeight = extent.MaxHeight };
    }

    private static HonuaSceneExtent3D? FromProtoExtent3D(Proto.Extent3D? extent) =>
        extent?.Extent is null
            ? null
            : new HonuaSceneExtent3D
            {
                MinX = extent.Extent.Xmin,
                MinY = extent.Extent.Ymin,
                MaxX = extent.Extent.Xmax,
                MaxY = extent.Extent.Ymax,
                MinHeight = extent.MinHeight,
                MaxHeight = extent.MaxHeight,
                SpatialReferenceWkid = extent.Extent.SpatialReference is { Wkid: > 0 } sr ? sr.Wkid : null,
            };

    private static HonuaSceneTileBoundingVolume? FromProtoBoundingVolume(Proto.BoundingVolume? volume) =>
        volume?.VolumeCase switch
        {
            Proto.BoundingVolume.VolumeOneofCase.Region => new HonuaSceneTileBoundingVolume { Region = FromProtoExtent3D(volume.Region) },
            Proto.BoundingVolume.VolumeOneofCase.Box => new HonuaSceneTileBoundingVolume { Box = volume.Box.Components.ToArray() },
            Proto.BoundingVolume.VolumeOneofCase.Sphere => new HonuaSceneTileBoundingVolume
            {
                Sphere = new HonuaSceneSphereVolume
                {
                    CenterX = volume.Sphere.CenterX,
                    CenterY = volume.Sphere.CenterY,
                    CenterZ = volume.Sphere.CenterZ,
                    Radius = volume.Sphere.Radius,
                },
            },
            _ => null,
        };

    private static string? FromProtoServingFormat(Proto.SceneServingFormat format) => format switch
    {
        Proto.SceneServingFormat.ThreeDTiles => "3d-tiles",
        Proto.SceneServingFormat.QuantizedMesh => "quantized-mesh",
        Proto.SceneServingFormat.Copc => "copc",
        _ => null,
    };

    private static string? FromProtoContentKind(Proto.SceneContentKind kind) => kind switch
    {
        Proto.SceneContentKind.ThreeDObject => "mesh",
        Proto.SceneContentKind.Building => "buildings",
        Proto.SceneContentKind.PointCloud => "point-cloud",
        Proto.SceneContentKind.Terrain => "terrain",
        Proto.SceneContentKind.Unclassified => "unclassified",
        Proto.SceneContentKind.Vector3D => "vector-3d",
        _ => null,
    };

    private static string? FromProtoEndpointFormat(Proto.SceneEndpointFormat format) => format switch
    {
        Proto.SceneEndpointFormat.ThreeDTiles => "3d-tiles",
        Proto.SceneEndpointFormat.I3S => "i3s",
        Proto.SceneEndpointFormat.QuantizedMesh => "quantized-mesh",
        Proto.SceneEndpointFormat.Copc => "copc",
        _ => null,
    };

    private static HonuaSceneTileContentType FromProtoTileContentType(Proto.TileContentType contentType) => contentType switch
    {
        Proto.TileContentType.B3Dm => HonuaSceneTileContentType.B3dm,
        Proto.TileContentType.I3Dm => HonuaSceneTileContentType.I3dm,
        Proto.TileContentType.Pnts => HonuaSceneTileContentType.Pnts,
        Proto.TileContentType.Glb => HonuaSceneTileContentType.Glb,
        _ => HonuaSceneTileContentType.Unspecified,
    };

    private static string? NullIfWhiteSpace(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
