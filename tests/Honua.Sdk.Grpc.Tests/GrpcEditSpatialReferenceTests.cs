// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Honua.Sdk.Grpc.Models;
using Moq;
using NetTopologySuite.Geometries;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public sealed class GrpcEditSpatialReferenceTests
{
    private const double WebMercatorX = -17566215.65;
    private const double WebMercatorY = 2427686.54;

    private readonly Mock<Proto.FeatureService.FeatureServiceClient> _service = new();
    private readonly List<Proto.ApplyEditsRequest> _sent = [];
    private int _describeCalls;

    [Fact]
    public async Task ApplyEditsAsync_GeoServicesGeometryInWgs84_IsReprojectedIntoWebMercatorLayer()
    {
        var client = CreateClient(new Proto.SpatialReference { Wkid = 3857 });

        await client.ApplyEditsAsync(Edits(new Feature
        {
            Geometry = new Dictionary<string, object?>
            {
                ["x"] = -157.8,
                ["y"] = 21.3,
                ["spatialReference"] = new Dictionary<string, object?> { ["wkid"] = 4326 },
            },
        }));

        AssertWebMercatorPoint(Assert.Single(_sent).Adds[0].Geometry);
    }

    [Fact]
    public async Task ApplyEditsAsync_GeometryInWebMercatorAlias_IsReprojectedIntoWgs84Layer()
    {
        var client = CreateClient(new Proto.SpatialReference { Wkid = 4326 });

        await client.ApplyEditsAsync(Edits(new Feature
        {
            Geometry = new Dictionary<string, object?>
            {
                ["x"] = WebMercatorX,
                ["y"] = WebMercatorY,
                ["spatialReference"] = new Dictionary<string, object?> { ["wkid"] = 102100, ["latestWkid"] = 3857 },
            },
        }));

        var point = Assert.IsType<Point>(GrpcGeometryConverter.ReadGeometry(Assert.Single(_sent).Adds[0].Geometry));
        Assert.InRange(point.X, -157.80001, -157.79999);
        Assert.InRange(point.Y, 21.29999, 21.30001);
    }

    [Fact]
    public async Task ApplyEditsAsync_NtsGeometryWithSrid_IsReprojectedIntoLayerCrs()
    {
        var client = CreateClient(new Proto.SpatialReference { Wkid = 102100, LatestWkid = 3857 });

        await client.ApplyEditsAsync(new ApplyEditsRequest
        {
            ServiceId = "parks",
            LayerId = 0,
            Updates = [new Feature { Id = 9, NtsGeometry = new Point(-157.8, 21.3) { SRID = 4326 } }],
        });

        AssertWebMercatorPoint(Assert.Single(_sent).Updates[0].Geometry);
    }

    [Fact]
    public async Task ApplyEditsAsync_GeometryAlreadyInLayerCrs_IsSentUnchanged()
    {
        var client = CreateClient(new Proto.SpatialReference { Wkid = 102100, LatestWkid = 3857 });
        var feature = new Feature { NtsGeometry = new Point(WebMercatorX, WebMercatorY) { SRID = 3857 } };

        await client.ApplyEditsAsync(Edits(feature));
        await client.ApplyEditsAsync(Edits(feature));

        Assert.All(_sent, request => AssertWebMercatorPoint(request.Adds[0].Geometry));
        Assert.Equal(2, _describeCalls);
    }

    [Fact]
    public async Task ApplyEditsAsync_ExplicitSpatialReferenceWinsOverNtsSrid()
    {
        var client = CreateClient(new Proto.SpatialReference { Wkid = 3857 });
        var point = new Point(-157.8, 21.3) { SRID = 3857 };

        await client.ApplyEditsAsync(Edits(Feature.WithGeometry(point, spatialReference: Honua.Sdk.Geometry.HonuaSpatialReference.Wgs84)));

        AssertWebMercatorPoint(Assert.Single(_sent).Adds[0].Geometry);
    }

    [Fact]
    public async Task ApplyEditsAsync_GeometryWithoutCrs_DoesNotDescribeLayer()
    {
        var client = CreateClient(new Proto.SpatialReference { Wkid = 3857 });

        await client.ApplyEditsAsync(Edits(new Feature { NtsGeometry = new Point(1, 2) }));

        Assert.Equal(0, _describeCalls);
        Assert.Single(_sent);
    }

    [Fact]
    public async Task ApplyEditsAsync_LayerCrsTheSdkCannotReproject_ThrowsNamingBothCrssWithoutSending()
    {
        var client = CreateClient(new Proto.SpatialReference { Wkid = 2227 });

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.ApplyEditsAsync(Edits(new Feature { NtsGeometry = new Point(-122.4, 37.8) { SRID = 4326 } })));

        Assert.Contains("EPSG:4326", error.Message, StringComparison.Ordinal);
        Assert.Contains("EPSG:2227", error.Message, StringComparison.Ordinal);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task ApplyEditsAsync_LayerCrsUnknown_ThrowsWithoutSending()
    {
        var client = CreateClient(layerSpatialReference: null);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.ApplyEditsAsync(Edits(new Feature { NtsGeometry = new Point(-157.8, 21.3) { SRID = 4326 } })));

        Assert.Empty(_sent);
    }

    [Fact]
    public async Task ApplyServiceEditsAsync_ReprojectsEachLayerIntoItsCrs()
    {
        Proto.ApplyServiceEditsRequest? captured = null;
        var client = CreateClient(new Proto.SpatialReference { Wkid = 3857 });
        _service
            .Setup(c => c.ApplyServiceEditsAsync(
                It.IsAny<Proto.ApplyServiceEditsRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Callback<Proto.ApplyServiceEditsRequest, Metadata, DateTime?, CancellationToken>((request, _, _, _) => captured = request)
            .Returns(Unary(new Proto.ApplyServiceEditsResponse()));

        await client.ApplyServiceEditsAsync(new ApplyServiceEditsRequest
        {
            ServiceId = "parks",
            Edits =
            [
                new ServiceLayerEdits { LayerId = 0, Adds = [new Feature { NtsGeometry = new Point(-157.8, 21.3) { SRID = 4326 } }] },
                new ServiceLayerEdits { LayerId = 1, Deletes = [4] },
            ],
        });

        Assert.NotNull(captured);
        AssertWebMercatorPoint(captured.Edits[0].Adds[0].Geometry);
        Assert.Equal(1, _describeCalls);
    }

    private HonuaGrpcClient CreateClient(Proto.SpatialReference? layerSpatialReference)
    {
        var describe = _service.Setup(c => c.DescribeLayerAsync(
            It.IsAny<Proto.DescribeLayerRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Callback(() => _describeCalls++);
        if (layerSpatialReference is null)
        {
            describe.Throws(new RpcException(new Status(StatusCode.Unimplemented, "DescribeLayer not supported")));
        }
        else
        {
            describe.Returns(Unary(new Proto.DescribeLayerResponse
            {
                Layer = new Proto.LayerDescriptor { ServiceId = "parks", LayerId = 0, SpatialReference = layerSpatialReference },
            }));
        }

        _service
            .Setup(c => c.ApplyEditsAsync(
                It.IsAny<Proto.ApplyEditsRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Callback<Proto.ApplyEditsRequest, Metadata, DateTime?, CancellationToken>((request, _, _, _) => _sent.Add(request))
            .Returns(Unary(new Proto.ApplyEditsResponse()));
        return new HonuaGrpcClient(_service.Object);
    }

    private static ApplyEditsRequest Edits(Feature feature) => new() { ServiceId = "parks", LayerId = 0, Adds = [feature] };

    private static void AssertWebMercatorPoint(Proto.Geometry geometry)
    {
        var point = Assert.IsType<Point>(GrpcGeometryConverter.ReadGeometry(geometry));
        Assert.InRange(point.X, WebMercatorX - 1, WebMercatorX + 1);
        Assert.InRange(point.Y, WebMercatorY - 1, WebMercatorY + 1);
    }

    private static AsyncUnaryCall<T> Unary<T>(T response) => new(
        Task.FromResult(response),
        Task.FromResult(new Metadata()),
        () => Status.DefaultSuccess,
        () => new Metadata(),
        () => { });
}
