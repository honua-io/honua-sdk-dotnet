// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Google.Protobuf;
using Grpc.Core;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Grpc.Models;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public sealed class HonuaSceneTileGrpcClientTests
{
    [Fact]
    public async Task GetTileAsync_BindsResolvedSceneIdAndAttachesCallMetadataAtInvocationTime()
    {
        Proto.GetTileRequest? capturedRequest = null;
        Metadata? capturedMetadata = null;
        var mockTileClient = new Mock<Proto.TileService.TileServiceClient>();
        mockTileClient
            .Setup(c => c.GetTileAsync(
                It.IsAny<Proto.GetTileRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.GetTileRequest, Metadata, DateTime?, CancellationToken>((req, meta, _, _) =>
            {
                capturedRequest = req;
                capturedMetadata = meta;
            })
            .Returns(CreateAsyncUnaryCall(new Proto.GetTileResponse
            {
                Tile = new Proto.Tile
                {
                    ContentType = Proto.TileContentType.B3Dm,
                    Content = ByteString.CopyFrom([1, 2, 3, 4]),
                    Node = new Proto.TileNode
                    {
                        NodeId = "root",
                        GeometricError = 12.5,
                        Lod = 0,
                        ChildNodeIds = { "child-0", "child-1" },
                        BoundingVolume = new Proto.BoundingVolume
                        {
                            Sphere = new Proto.SphereVolume { CenterX = 1, CenterY = 2, CenterZ = 3, Radius = 40 },
                        },
                    },
                },
            }));

        var delivery = CreateDelivery("protected-campus", HonuaGrpcTransport.Native, new Uri("https://grpc.example.test:8443"));
        var options = new HonuaGrpcClientOptions
        {
            BaseAddress = new Uri("https://grpc.example.test:8443"),
            BearerToken = "runtime-bearer-token",
        };
        await using var client = new HonuaSceneTileGrpcClient(delivery, mockTileClient.Object, options);

        var tile = await client.GetTileAsync("root");

        Assert.Equal("protected-campus", capturedRequest?.SceneId);
        Assert.Equal("root", capturedRequest?.NodeId);
        Assert.Equal("Bearer runtime-bearer-token", capturedMetadata?.GetValue("authorization"));
        Assert.Equal("root", tile.Node.NodeId);
        Assert.Equal(HonuaSceneTileContentType.B3dm, tile.ContentType);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, tile.Content.ToArray());
        Assert.Equal(40, tile.Node.BoundingVolume?.Sphere?.Radius);
        Assert.Equal(["child-0", "child-1"], tile.Node.ChildNodeIds);
    }

    [Fact]
    public async Task StreamTilesAsync_StreamsTilesWithFilters()
    {
        Proto.StreamTilesRequest? capturedRequest = null;
        var mockTileClient = new Mock<Proto.TileService.TileServiceClient>();
        mockTileClient
            .Setup(c => c.StreamTiles(
                It.IsAny<Proto.StreamTilesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.StreamTilesRequest, Metadata, DateTime?, CancellationToken>((req, _, _, _) => capturedRequest = req)
            .Returns(CreateAsyncServerStreamingCall(CreateSampleStreamTiles()));

        var delivery = CreateDelivery("downtown-buildings", HonuaGrpcTransport.GrpcWeb, new Uri("https://maps.example.test"));
        await using var client = new HonuaSceneTileGrpcClient(delivery, mockTileClient.Object, new Metadata());

        var tiles = new List<HonuaSceneTile>();
        await foreach (var tile in client.StreamTilesAsync(CreateSampleStreamRequest()))
        {
            tiles.Add(tile);
        }

        Assert.Equal("downtown-buildings", capturedRequest?.SceneId);
        Assert.Equal(1, capturedRequest?.MinLod);
        Assert.Equal(2, capturedRequest?.MaxLod);
        Assert.Equal(5.0, capturedRequest?.MaxGeometricError);
        Assert.Equal(2, tiles.Count);
        Assert.Equal(HonuaSceneTileContentType.Glb, tiles[0].ContentType);
        Assert.Equal(12, tiles[0].Node.BoundingVolume?.Box?.Count);
        Assert.Equal(HonuaSceneTileContentType.Pnts, tiles[1].ContentType);
        Assert.Equal(100, tiles[1].Node.BoundingVolume?.Region?.MaxHeight);
    }

    [Fact]
    public async Task StreamTilesAsync_WrapsRpcFailureWithFailureReceipt()
    {
        var mockTileClient = new Mock<Proto.TileService.TileServiceClient>();
        mockTileClient
            .Setup(c => c.StreamTiles(
                It.IsAny<Proto.StreamTilesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(CreateFailingServerStreamingCall(new RpcException(new Status(StatusCode.PermissionDenied, "denied"))));

        var delivery = CreateDelivery("downtown-buildings", HonuaGrpcTransport.GrpcWeb, new Uri("https://maps.example.test"));
        await using var client = new HonuaSceneTileGrpcClient(delivery, mockTileClient.Object, new Metadata());

        var ex = await Assert.ThrowsAsync<HonuaGrpcException>(async () =>
        {
            await foreach (var _ in client.StreamTilesAsync())
            {
                Assert.Fail("Expected RPC failure before receiving a tile.");
            }
        });
        Assert.Equal(StatusCode.PermissionDenied, ex.StatusCode);
        Assert.NotNull(ex.FailureReceipt);
    }

    [Fact]
    public async Task OpenTileDelivery_SelectsResolvedTargetAndRejectsInsecureNonLoopbackCredentials()
    {
        var mockSceneClient = new Mock<Proto.SceneService.SceneServiceClient>();
        var sceneOptions = new HonuaGrpcClientOptions
        {
            BaseAddress = new Uri("https://catalog.example.test"),
            BearerToken = "runtime-bearer-token",
            AllowedTileOrigins = [new Uri("https://tiles-edge.example.test:8443"), new Uri("http://tiles-edge.example.test:8081")],
        };
        var sceneClient = new HonuaSceneGrpcClient(mockSceneClient.Object, sceneOptions);

        var httpsDelivery = CreateDelivery("scene-1", HonuaGrpcTransport.GrpcWeb, new Uri("https://tiles-edge.example.test:8443"));
        await using (var opened = sceneClient.OpenTileDelivery(httpsDelivery))
        {
            Assert.Equal("scene-1", opened.SceneId);
            Assert.Equal(new Uri("https://tiles-edge.example.test:8443"), opened.TargetUri);
            Assert.Equal(HonuaGrpcTransport.GrpcWeb, opened.TransportProfile);
        }

        var insecureDelivery = CreateDelivery("scene-1", HonuaGrpcTransport.Native, new Uri("http://tiles-edge.example.test:8081"));
        Assert.Throws<HonuaConfigurationException>(() => sceneClient.OpenTileDelivery(insecureDelivery));
    }

    [Theory]
    [InlineData("https://tiles.example.test", false)]
    [InlineData("https://catalog.example.test:8443", false)]
    [InlineData("https://CATALOG.example.test/base", true)]
    [InlineData("https://listed.example.test", true)]
    public void OpenTileDelivery_OpensOnlyTheConfiguredAndTheListedOrigins(string target, bool opens)
    {
        using var scenes = new HonuaSceneGrpcClient(Microsoft.Extensions.Options.Options.Create(new HonuaGrpcClientOptions
        {
            BaseAddress = new Uri("https://catalog.example.test"),
            ApiKey = "key",
            AllowedTileOrigins = [new Uri("https://listed.example.test")],
        }));

        var failure = Record.Exception(() => scenes.OpenTileDelivery(CreateDelivery("scene-1", HonuaGrpcTransport.GrpcWeb, new Uri(target))).Dispose());

        Assert.Equal(opens ? null : typeof(HonuaConfigurationException), failure?.GetType());
    }

    internal static HonuaSceneGrpcTileDelivery CreateDelivery(
        string sceneId,
        HonuaGrpcTransport profile,
        Uri targetUri) => new()
        {
            TargetUri = targetUri,
            Authority = targetUri.IsDefaultPort ? targetUri.Host : $"{targetUri.Host}:{targetUri.Port}",
            TransportProfile = profile,
            TlsRequired = string.Equals(targetUri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase),
            ServiceName = "geospatial.v1.TileService",
            SceneId = sceneId,
            GetTile = new HonuaSceneGrpcOperation
            {
                FullMethodName = "geospatial.v1.TileService/GetTile",
                CallShape = HonuaSceneGrpcCallShape.Unary,
            },
            StreamTiles = new HonuaSceneGrpcOperation
            {
                FullMethodName = "geospatial.v1.TileService/StreamTiles",
                CallShape = HonuaSceneGrpcCallShape.ServerStreaming,
            },
        };

    private static AsyncUnaryCall<T> CreateAsyncUnaryCall<T>(T response)
        => new(
            Task.FromResult(response),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            static () => { });

    private static AsyncServerStreamingCall<T> CreateAsyncServerStreamingCall<T>(IReadOnlyList<T> items)
        => new(
            new TestAsyncStreamReader<T>(items),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            static () => { });

    private static IReadOnlyList<Proto.Tile> CreateSampleStreamTiles() =>
    [
        new Proto.Tile
        {
            ContentType = Proto.TileContentType.Glb,
            Content = ByteString.CopyFrom([9, 8]),
            Node = new Proto.TileNode
            {
                NodeId = "lod1-a",
                Lod = 1,
                GeometricError = 4.0,
                BoundingVolume = new Proto.BoundingVolume
                {
                    Box = new Proto.BoxVolume { Components = { 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1 } },
                },
            },
        },
        new Proto.Tile
        {
            ContentType = Proto.TileContentType.Pnts,
            Content = ByteString.CopyFrom([7]),
            Node = new Proto.TileNode
            {
                NodeId = "lod2-b",
                Lod = 2,
                GeometricError = 1.5,
                BoundingVolume = new Proto.BoundingVolume
                {
                    Region = new Proto.Extent3D
                    {
                        Extent = new Proto.Extent { Xmin = -2.7, Ymin = 0.3, Xmax = -2.6, Ymax = 0.4 },
                        MinHeight = 0,
                        MaxHeight = 100,
                    },
                },
            },
        },
    ];

    private static HonuaSceneTileStreamRequest CreateSampleStreamRequest() => new()
    {
        MinLod = 1,
        MaxLod = 2,
        MaxGeometricError = 5.0,
        Extent = new HonuaSceneExtent3D
        {
            MinX = -157.9,
            MinY = 21.2,
            MaxX = -157.8,
            MaxY = 21.3,
            MinHeight = 0,
            MaxHeight = 250,
            SpatialReferenceWkid = 4326,
        },
    };

    private static AsyncServerStreamingCall<Proto.Tile> CreateFailingServerStreamingCall(RpcException exception)
        => new(
            new FailingAsyncStreamReader<Proto.Tile>(exception),
            Task.FromResult(new Metadata()),
            () => exception.Status,
            () => new Metadata(),
            static () => { });

    private sealed class FailingAsyncStreamReader<T>(RpcException exception) : IAsyncStreamReader<T>
    {
        public T Current => throw new InvalidOperationException();

        public Task<bool> MoveNext(CancellationToken cancellationToken) => Task.FromException<bool>(exception);
    }

    private sealed class TestAsyncStreamReader<T>(IReadOnlyList<T> items) : IAsyncStreamReader<T>
    {
        private int _index = -1;

        public T Current => items[_index];

        public Task<bool> MoveNext(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _index++;
            return Task.FromResult(_index < items.Count);
        }
    }
}
