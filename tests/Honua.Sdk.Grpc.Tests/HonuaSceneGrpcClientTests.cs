// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Grpc.Core;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Grpc.Conversion;
using Honua.Sdk.Grpc.Models;
using Honua.Sdk.Scenes;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public sealed class HonuaSceneGrpcClientTests
{
    [Fact]
    public async Task ListScenesAsync_MapsExtentPaginationAndIndependentAxesIncludingUnclassified()
    {
        Proto.ListScenesRequest? captured = null;
        Metadata? capturedMetadata = null;
        var mockClient = new Mock<Proto.SceneService.SceneServiceClient>();
        mockClient
            .Setup(c => c.ListScenesAsync(
                It.IsAny<Proto.ListScenesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.ListScenesRequest, Metadata, DateTime?, CancellationToken>((req, meta, _, _) =>
            {
                captured = req;
                capturedMetadata = meta;
            })
            .Returns(CreateAsyncUnaryCall(CreateSampleListResponse()));

        var client = new HonuaSceneGrpcClient(mockClient.Object, new Metadata { { "x-api-key", "secret-key" } });
        var result = await client.ListScenesAsync(new HonuaSceneGrpcListRequest
        {
            Extent = new HonuaSceneExtent3D
            {
                MinX = -158.0,
                MinY = 21.0,
                MaxX = -157.0,
                MaxY = 22.0,
                MinHeight = 0,
                MaxHeight = 500,
                SpatialReferenceWkid = 4326,
            },
            PageSize = 25,
            PageToken = "cursor-1",
        });

        Assert.Equal(25, captured?.PageSize);
        Assert.Equal("cursor-1", captured?.PageToken);
        Assert.Equal(4326, captured?.Extent.Extent.SpatialReference.Wkid);
        Assert.Equal("secret-key", capturedMetadata?.GetValue("x-api-key"));
        Assert.Equal("cursor-2", result.NextPageToken);
        Assert.Equal(3, result.Scenes.Count);

        Assert.Equal("3d-tiles", result.Scenes[0].ServingFormat);
        Assert.Equal("buildings", result.Scenes[0].ContentKind);
        Assert.Equal("copc", result.Scenes[1].ServingFormat);
        Assert.Equal("point-cloud", result.Scenes[1].ContentKind);
        Assert.True(result.Scenes[1].Auth.RequiresAuthentication);
        Assert.Equal("3d-tiles", result.Scenes[2].ServingFormat);
        Assert.Equal("unclassified", result.Scenes[2].ContentKind);
        Assert.NotEqual("mesh", result.Scenes[2].ContentKind);
        Assert.NotEqual("3d-object", result.Scenes[2].ContentKind);
    }

    [Fact]
    public async Task GetSceneAsync_MapsMetadataLinksAndWrapsRpcErrorsWithFailureReceipt()
    {
        var mockClient = new Mock<Proto.SceneService.SceneServiceClient>();
        mockClient
            .Setup(c => c.GetSceneAsync(
                It.IsAny<Proto.GetSceneRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(CreateAsyncUnaryCall(new Proto.GetSceneResponse
            {
                Scene = new Proto.SceneMetadata
                {
                    SceneId = "downtown-buildings",
                    Title = "Downtown Buildings",
                    Description = "CityGML footprints",
                    ServingFormat = Proto.SceneServingFormat.ThreeDTiles,
                    ContentKind = Proto.SceneContentKind.Building,
                    Edition = "pro",
                    Auth = new Proto.SceneAuthRequirement { RequiresAuthentication = false },
                    Links =
                    {
                        new Proto.SceneLink
                        {
                            Rel = "self",
                            Href = "https://maps.example.test/api/scenes/downtown-buildings",
                            MediaType = "application/json",
                            Title = "Scene metadata",
                        },
                    },
                },
            }));

        var client = new HonuaSceneGrpcClient(mockClient.Object, new Metadata());
        var scene = await client.GetSceneAsync("downtown-buildings");

        Assert.Equal("downtown-buildings", scene.Id);
        Assert.Equal("Downtown Buildings", scene.Name);
        Assert.Equal("3d-tiles", scene.ServingFormat);
        Assert.Equal("buildings", scene.ContentKind);
        Assert.Equal("pro", scene.Edition);
        Assert.Equal(new Uri("https://maps.example.test/api/scenes/downtown-buildings"), Assert.Single(scene.Links).Href);

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetSceneAsync("  "));

        var failingMock = new Mock<Proto.SceneService.SceneServiceClient>();
        failingMock
            .Setup(c => c.GetSceneAsync(
                It.IsAny<Proto.GetSceneRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.PermissionDenied, "denied")));
        var failingClient = new HonuaSceneGrpcClient(failingMock.Object, new Metadata());

        var ex = await Assert.ThrowsAsync<HonuaGrpcException>(() => failingClient.GetSceneAsync("protected"));
        Assert.Equal(StatusCode.PermissionDenied, ex.StatusCode);
        Assert.NotNull(ex.FailureReceipt);
    }

    [Fact]
    public async Task ResolveSceneAsync_MapsDiscriminatedHttpAndGrpcTileDeliveriesAndProjectsCatalogResolution()
    {
        var mockClient = new Mock<Proto.SceneService.SceneServiceClient>();
        mockClient
            .Setup(c => c.ResolveSceneAsync(
                It.IsAny<Proto.ResolveSceneRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(CreateAsyncUnaryCall(CreateSampleResolveResponse()));

        var client = new HonuaSceneGrpcClient(mockClient.Object, new Metadata());
        var resolution = await client.ResolveSceneAsync("protected-campus");

        Assert.Equal("protected-campus", resolution.SceneId);
        Assert.Equal("3d-tiles", resolution.ServingFormat);
        Assert.Equal("mesh", resolution.ContentKind);
        Assert.Equal(3, resolution.Endpoints.Count);

        var httpEp = resolution.SelectHttpEndpoint("3d-tiles");
        Assert.NotNull(httpEp);
        Assert.Equal(HonuaSceneGrpcDeliveryKind.Http, httpEp.DeliveryKind);
        Assert.Null(httpEp.GrpcTile);
        Assert.Equal("POST", httpEp.Http!.AccessSession!.Method);
        Assert.Equal(new Uri("https://maps.example.test/scenes/protected-campus/access-envelope"), httpEp.Http.AccessSession.Href);

        var nativeGrpcEp = resolution.SelectGrpcTileEndpoint("3d-tiles", HonuaGrpcTransport.Native);
        Assert.NotNull(nativeGrpcEp);
        Assert.Equal(HonuaSceneGrpcDeliveryKind.GrpcTile, nativeGrpcEp.DeliveryKind);
        Assert.Null(nativeGrpcEp.Http);
        Assert.Equal(new Uri("https://grpc.example.test:8443"), nativeGrpcEp.GrpcTile!.TargetUri);
        Assert.Equal("grpc.example.test:8443", nativeGrpcEp.GrpcTile.Authority);
        Assert.True(nativeGrpcEp.GrpcTile.TlsRequired);
        Assert.Equal("geospatial.v1.TileService", nativeGrpcEp.GrpcTile.ServiceName);
        Assert.Equal("geospatial.v1.TileService/GetTile", nativeGrpcEp.GrpcTile.GetTile.FullMethodName);
        Assert.Equal(HonuaSceneGrpcCallShape.Unary, nativeGrpcEp.GrpcTile.GetTile.CallShape);
        Assert.Equal("geospatial.v1.TileService/StreamTiles", nativeGrpcEp.GrpcTile.StreamTiles.FullMethodName);
        Assert.Equal(HonuaSceneGrpcCallShape.ServerStreaming, nativeGrpcEp.GrpcTile.StreamTiles.CallShape);

        var webGrpcEp = resolution.SelectGrpcTileEndpoint("3d-tiles", HonuaGrpcTransport.GrpcWeb);
        Assert.NotNull(webGrpcEp);
        Assert.Equal(HonuaGrpcTransport.GrpcWeb, webGrpcEp.GrpcTile!.TransportProfile);

        var catalogProjection = resolution.ToCatalogResolution();
        var projectedHttp = Assert.Single(catalogProjection.Endpoints);
        Assert.Equal("3d-tiles", projectedHttp.EndpointFormat);
        Assert.Equal("POST", projectedHttp.AccessSession!.Method);

        var json = JsonSerializer.Serialize(resolution, HonuaSceneGrpcJsonContext.Default.HonuaSceneGrpcResolution);
        Assert.Contains("\"method\":\"POST\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("secret", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ResolveSceneAsync_EmptyEndpointsNeverSynthesizesDelivery()
    {
        var mockClient = new Mock<Proto.SceneService.SceneServiceClient>();
        mockClient
            .Setup(c => c.ResolveSceneAsync(
                It.IsAny<Proto.ResolveSceneRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(CreateAsyncUnaryCall(new Proto.ResolveSceneResponse
            {
                SceneId = "suppressed-scene",
                ServingFormat = Proto.SceneServingFormat.ThreeDTiles,
                ContentKind = Proto.SceneContentKind.Unclassified,
            }));

        var client = new HonuaSceneGrpcClient(mockClient.Object, new Metadata());
        var resolution = await client.ResolveSceneAsync("suppressed-scene");

        Assert.Equal("unclassified", resolution.ContentKind);
        Assert.Empty(resolution.Endpoints);
        Assert.Null(resolution.SelectGrpcTileEndpoint());
        Assert.Null(resolution.SelectHttpEndpoint("3d-tiles"));
    }

    [Theory]
    [MemberData(nameof(InvalidGrpcDeliveries))]
    public async Task ResolveSceneAsync_FailsClosedOnMalformedOrUnsafeGrpcDelivery(Proto.SceneGrpcTileDelivery badDelivery)
    {
        var mockClient = new Mock<Proto.SceneService.SceneServiceClient>();
        mockClient
            .Setup(c => c.ResolveSceneAsync(
                It.IsAny<Proto.ResolveSceneRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(CreateAsyncUnaryCall(new Proto.ResolveSceneResponse
            {
                SceneId = "scene-1",
                Endpoints =
                {
                    new Proto.ResolvedSceneEndpoint
                    {
                        EndpointId = "scene-1:3d-tiles:grpc",
                        EndpointFormat = Proto.SceneEndpointFormat.ThreeDTiles,
                        GrpcTile = badDelivery,
                    },
                },
            }));

        var client = new HonuaSceneGrpcClient(mockClient.Object, new Metadata());
        var ex = await Assert.ThrowsAsync<HonuaGrpcException>(() => client.ResolveSceneAsync("scene-1"));
        Assert.Equal(StatusCode.DataLoss, ex.StatusCode);
        Assert.NotNull(ex.FailureReceipt);
    }

    [Fact]
    public async Task ResolveSceneAsync_RejectsUserInfoOnHttpDeliveryAndAccessSession()
    {
        var mockClient = new Mock<Proto.SceneService.SceneServiceClient>();
        mockClient
            .Setup(c => c.ResolveSceneAsync(
                It.IsAny<Proto.ResolveSceneRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(CreateAsyncUnaryCall(new Proto.ResolveSceneResponse
            {
                SceneId = "scene-1",
                Endpoints =
                {
                    new Proto.ResolvedSceneEndpoint
                    {
                        EndpointId = "scene-1:3d-tiles:http",
                        EndpointFormat = Proto.SceneEndpointFormat.ThreeDTiles,
                        Http = new Proto.SceneHttpDelivery
                        {
                            Url = "https://user:pass@maps.example.test/scenes/scene-1/tileset.json",
                        },
                    },
                },
            }));

        var client = new HonuaSceneGrpcClient(mockClient.Object, new Metadata());
        await Assert.ThrowsAsync<HonuaGrpcException>(() => client.ResolveSceneAsync("scene-1"));
    }

    public static IEnumerable<object[]> InvalidGrpcDeliveries()
    {
        yield return [CreateValidProtoTileDelivery(d => d.TargetUri = "https://user:pass@grpc.example.test:8443")];
        yield return [CreateValidProtoTileDelivery(d => d.TargetUri = "/relative/path")];
        yield return [CreateValidProtoTileDelivery(d => { d.TargetUri = "http://grpc.example.test:8081"; d.Authority = "grpc.example.test:8081"; d.TlsRequired = true; })];
        yield return [CreateValidProtoTileDelivery(d => d.Authority = "evil.example.test:8443")];
        yield return [CreateValidProtoTileDelivery(d => d.TransportProfile = Proto.SceneGrpcTransportProfile.Unspecified)];
        yield return [CreateValidProtoTileDelivery(d => d.ServiceName = "geospatial.v1.FeatureService")];
        yield return [CreateValidProtoTileDelivery(d => d.SceneId = "other-scene")];
        yield return [CreateValidProtoTileDelivery(d => d.GetTile.FullMethodName = "geospatial.v1.TileService/Other")];
        yield return [CreateValidProtoTileDelivery(d => d.GetTile.CallShape = Proto.SceneGrpcCallShape.ServerStreaming)];
        yield return [CreateValidProtoTileDelivery(d => d.StreamTiles.CallShape = Proto.SceneGrpcCallShape.Unary)];
    }

    private static Proto.SceneGrpcTileDelivery CreateValidProtoTileDelivery(Action<Proto.SceneGrpcTileDelivery> mutate)
    {
        var delivery = new Proto.SceneGrpcTileDelivery
        {
            TargetUri = "https://grpc.example.test:8443",
            Authority = "grpc.example.test:8443",
            TransportProfile = Proto.SceneGrpcTransportProfile.Grpc,
            TlsRequired = true,
            ServiceName = "geospatial.v1.TileService",
            SceneId = "scene-1",
            GetTile = new Proto.SceneGrpcOperation { FullMethodName = "geospatial.v1.TileService/GetTile", CallShape = Proto.SceneGrpcCallShape.Unary },
            StreamTiles = new Proto.SceneGrpcOperation { FullMethodName = "geospatial.v1.TileService/StreamTiles", CallShape = Proto.SceneGrpcCallShape.ServerStreaming },
        };
        mutate(delivery);
        return delivery;
    }

    private static AsyncUnaryCall<T> CreateAsyncUnaryCall<T>(T response) =>
        new(Task.FromResult(response), Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => new Metadata(), static () => { });

    private static Proto.ListScenesResponse CreateSampleListResponse() => new()
    {
        NextPageToken = "cursor-2",
        Scenes =
        {
            new Proto.SceneMetadata
            {
                SceneId = "downtown-buildings",
                Title = "Downtown Buildings",
                ServingFormat = Proto.SceneServingFormat.ThreeDTiles,
                ContentKind = Proto.SceneContentKind.Building,
                Auth = new Proto.SceneAuthRequirement { RequiresAuthentication = false },
            },
            new Proto.SceneMetadata
            {
                SceneId = "lidar-harbor",
                Title = "Harbor LiDAR",
                ServingFormat = Proto.SceneServingFormat.Copc,
                ContentKind = Proto.SceneContentKind.PointCloud,
                Auth = new Proto.SceneAuthRequirement { RequiresAuthentication = true, Schemes = { "Bearer", "ApiKey" } },
            },
            new Proto.SceneMetadata
            {
                SceneId = "legacy-scene",
                Title = "Legacy Scene",
                ServingFormat = Proto.SceneServingFormat.ThreeDTiles,
                ContentKind = Proto.SceneContentKind.Unclassified,
            },
        },
    };

    private static Proto.ResolveSceneResponse CreateSampleResolveResponse() => new()
    {
        SceneId = "protected-campus",
        ServingFormat = Proto.SceneServingFormat.ThreeDTiles,
        ContentKind = Proto.SceneContentKind.ThreeDObject,
        Capabilities = { "3d-tiles" },
        Auth = new Proto.SceneAuthRequirement { RequiresAuthentication = true, Schemes = { "Bearer", "ApiKey" } },
        Links = { new Proto.SceneLink { Rel = "self", Href = "https://maps.example.test/api/scenes/protected-campus" } },
        Endpoints =
        {
            new Proto.ResolvedSceneEndpoint
            {
                EndpointId = "protected-campus:3d-tiles:http",
                EndpointFormat = Proto.SceneEndpointFormat.ThreeDTiles,
                MediaType = "application/json",
                Auth = new Proto.SceneAuthRequirement { RequiresAuthentication = true, Schemes = { "Bearer" } },
                Http = new Proto.SceneHttpDelivery
                {
                    Url = "https://maps.example.test/scenes/protected-campus/tileset.json",
                    AccessSession = new Proto.SceneAccessSessionAffordance { Href = "https://maps.example.test/scenes/protected-campus/access-envelope", Method = "POST" },
                },
            },
            new Proto.ResolvedSceneEndpoint
            {
                EndpointId = "protected-campus:3d-tiles:grpc",
                EndpointFormat = Proto.SceneEndpointFormat.ThreeDTiles,
                MediaType = "application/grpc",
                Auth = new Proto.SceneAuthRequirement { RequiresAuthentication = true, Schemes = { "Bearer", "ApiKey" } },
                GrpcTile = CreateValidProtoTileDelivery(d => d.SceneId = "protected-campus"),
            },
            new Proto.ResolvedSceneEndpoint
            {
                EndpointId = "protected-campus:3d-tiles:grpc-web",
                EndpointFormat = Proto.SceneEndpointFormat.ThreeDTiles,
                MediaType = "application/grpc-web",
                Auth = new Proto.SceneAuthRequirement { RequiresAuthentication = true, Schemes = { "Bearer", "ApiKey" } },
                GrpcTile = CreateValidProtoTileDelivery(d =>
                {
                    d.SceneId = "protected-campus";
                    d.TargetUri = "https://maps.example.test";
                    d.Authority = "maps.example.test";
                    d.TransportProfile = Proto.SceneGrpcTransportProfile.GrpcWeb;
                }),
            },
        },
    };
}
