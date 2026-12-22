// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Grpc.Core;
using Grpc.Net.Client;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Grpc.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public class HonuaGrpcClientTests
{
    [Fact]
    public async Task QueryFeaturesAsync_DelegatesToStub()
    {
        var protoResponse = new Proto.QueryFeaturesResponse
        {
            ObjectIdFieldName = "OBJECTID",
            GeometryType = Proto.GeometryType.Point,
        };

        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(CreateAsyncUnaryCall(protoResponse));

        var client = new HonuaGrpcClient(mockClient.Object);
        var request = new Models.QueryFeaturesRequest
        {
            ServiceId = "test-svc",
            LayerId = 0,
        };

        var result = await client.QueryFeaturesAsync(request);

        Assert.Equal("OBJECTID", result.ObjectIdFieldName);
        Assert.Equal(Models.GeometryType.Point, result.GeometryType);
    }

    [Fact]
    public async Task GetDescriptorAsync_SharedAbstraction_QueriesSchemaAndExtent()
    {
        var capturedRequests = new List<Proto.QueryFeaturesRequest>();
        var schemaResponse = new Proto.QueryFeaturesResponse
        {
            ObjectIdFieldName = "OBJECTID",
            GeometryType = Proto.GeometryType.Polygon,
            SpatialReference = new Proto.SpatialReference { Wkid = 3857 }
        };
        schemaResponse.Fields.Add(new Proto.FieldDefinition
        {
            Name = "NAME",
            FieldType = Proto.FieldType.String,
            Length = 255,
            Nullable = true
        });
        var extentResponse = new Proto.QueryFeaturesResponse
        {
            Extent = new Proto.Extent
            {
                Xmin = -180,
                Ymin = -90,
                Xmax = 180,
                Ymax = 90,
                SpatialReference = new Proto.SpatialReference { Wkid = 4326 }
            }
        };
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        mockClient
            .Setup(c => c.DescribeLayerAsync(
                It.IsAny<Proto.DescribeLayerRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.Unimplemented, "DescribeLayer not supported")));
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.QueryFeaturesRequest, Metadata, DateTime?, CancellationToken>((req, _, _, _) => capturedRequests.Add(req))
            .Returns<Proto.QueryFeaturesRequest, Metadata, DateTime?, CancellationToken>(
                (req, _, _, _) => CreateAsyncUnaryCall(req.ReturnExtentOnly ? extentResponse : schemaResponse));
        var client = new HonuaGrpcClient(mockClient.Object);

        var descriptor = await ((IHonuaFeatureDescriptorClient)client).GetDescriptorAsync(new SourceDescriptor
        {
            Id = "parcels",
            Protocol = FeatureProtocolIds.Grpc,
            Locator = new SourceLocator { ServiceId = "svc", LayerId = 1 }
        });

        Assert.Equal(2, capturedRequests.Count);
        Assert.Equal(0, capturedRequests[0].ResultRecordCountLong);
        Assert.False(capturedRequests[0].ReturnGeometry);
        Assert.True(capturedRequests[1].ReturnExtentOnly);
        Assert.NotNull(descriptor.Schema);
        Assert.Equal("OBJECTID", descriptor.Schema.ObjectIdField);
        Assert.Equal(FeatureSpatialGeometryType.Polygon, descriptor.Schema.GeometryType);
        Assert.Equal("EPSG:3857", descriptor.Schema.SpatialReference);
        Assert.Equal("EPSG:4326", descriptor.Schema.Extent?.Crs);
        Assert.Equal("NAME", descriptor.Schema.Fields[0].Name);
        Assert.Equal("String", descriptor.Schema.Fields[0].Type);
        Assert.Equal(255, descriptor.Schema.Fields[0].Length);
        Assert.DoesNotContain(FeatureCapabilities.QueryAggregate, descriptor.Capabilities);
        Assert.Contains(FeatureCapabilities.QueryExtent, descriptor.Capabilities);
        Assert.Contains(FeatureCapabilities.QueryRelated, descriptor.Capabilities);
        Assert.Contains(FeatureCapabilities.Attachments, descriptor.Capabilities);
        Assert.DoesNotContain(FeatureCapabilities.SpatialRelationships, descriptor.Capabilities);
        Assert.DoesNotContain(FeatureCapabilities.TimeFilter, descriptor.Capabilities);
    }

    [Fact]
    public async Task QueryFeaturesAsync_AppliesConfiguredDeadline()
    {
        var timeout = TimeSpan.FromSeconds(30);
        DateTime? capturedDeadline = null;
        var protoResponse = new Proto.QueryFeaturesResponse();

        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.QueryFeaturesRequest, Metadata, DateTime?, CancellationToken>(
                (_, _, deadline, _) => capturedDeadline = deadline)
            .Returns(CreateAsyncUnaryCall(protoResponse));

        var client = new HonuaGrpcClient(mockClient.Object, new HonuaGrpcClientOptions
        {
            EnableCompressionNegotiation = false,
            Timeout = timeout
        });
        var before = DateTime.UtcNow;

        await client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "test-svc", LayerId = 0 });

        Assert.NotNull(capturedDeadline);
        Assert.InRange(capturedDeadline.Value, before.Add(timeout).AddSeconds(-1), DateTime.UtcNow.Add(timeout).AddSeconds(1));
    }

    [Fact]
    public void Constructor_InvalidTimeout_Throws()
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();

        var ex = Assert.Throws<Honua.Sdk.Abstractions.HonuaConfigurationException>(() =>
            new HonuaGrpcClient(mockClient.Object, new HonuaGrpcClientOptions
            {
                Timeout = TimeSpan.FromMilliseconds(10)
            }));

        Assert.Contains("timeout", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task QueryAsync_SharedAbstraction_DelegatesToGrpcQuery()
    {
        Proto.QueryFeaturesRequest? capturedRequest = null;
        var protoResponse = new Proto.QueryFeaturesResponse
        {
            ObjectIdFieldName = "OBJECTID",
            GeometryType = Proto.GeometryType.Point,
            ExceededTransferLimit = true,
            Count = 12,
            Extent = new Proto.Extent
            {
                Xmin = -180,
                Ymin = -90,
                Xmax = 180,
                Ymax = 90,
                SpatialReference = new Proto.SpatialReference { Wkid = 4326 },
            },
        };
        protoResponse.ObjectIds.AddRange([42L, 43L]);
        var feature = new Proto.Feature { Id = 42 };
        feature.Attributes["name"] = new Proto.AttributeValue { StringValue = "Park" };
        protoResponse.Features.Add(feature);

        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.QueryFeaturesRequest, Metadata, DateTime?, CancellationToken>((req, _, _, _) => capturedRequest = req)
            .Returns(CreateAsyncUnaryCall(protoResponse));

        var client = new HonuaGrpcClient(mockClient.Object);

        var result = await ((IHonuaFeatureQueryClient)client).QueryAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { ServiceId = "test-svc", LayerId = 0 },
            Filter = "status = 'open'",
            FilterLanguage = FeatureFilterLanguage.SqlWhere,
            Ids = [42],
            Fields = ["name"],
            IncludeGeometry = false,
            Offset = 5,
            Limit = 10,
            OrderBy = "name ASC",
            ReturnDistinct = true,
            ReturnCountOnly = true,
            ReturnIdsOnly = true,
            ReturnExtentOnly = true,
            OutputCrs = "EPSG:3857",
        });

        Assert.NotNull(capturedRequest);
        Assert.Equal("test-svc", capturedRequest.ServiceId);
        Assert.Equal(0, capturedRequest.LayerId);
        Assert.Equal("status = 'open'", capturedRequest.Where);
        Assert.Equal([42L], capturedRequest.ObjectIds);
        Assert.Equal(["name"], capturedRequest.OutFields);
        Assert.False(capturedRequest.ReturnGeometry);
        Assert.Equal(5, capturedRequest.ResultOffsetLong);
        Assert.Equal(10, capturedRequest.ResultRecordCountLong);
        Assert.Equal("name ASC", capturedRequest.OrderBy);
        Assert.True(capturedRequest.ReturnDistinct);
        Assert.True(capturedRequest.ReturnCountOnly);
        Assert.True(capturedRequest.ReturnIdsOnly);
        Assert.True(capturedRequest.ReturnExtentOnly);
        Assert.Equal(3857, capturedRequest.OutSr.Wkid);
        Assert.Equal("grpc", result.ProviderName);
        Assert.Equal(12, result.NumberMatched);
        Assert.Equal([42L, 43L], result.ObjectIds);
        Assert.NotNull(result.Extent);
        Assert.Equal("EPSG:4326", result.Extent.Crs);
        Assert.True(result.HasMoreResults);
        Assert.Single(result.Features);
        Assert.Equal("42", result.Features[0].Id);
        Assert.Equal("Park", result.Features[0].Attributes["name"].GetString());
    }

    [Fact]
    public async Task QueryAsync_SharedAbstraction_UnsupportedTimeFilterThrows()
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        var client = new HonuaGrpcClient(mockClient.Object);

        var ex = await Assert.ThrowsAsync<NotSupportedException>(
            () => ((IHonuaFeatureQueryClient)client).QueryAsync(new FeatureQueryRequest
            {
                Source = new FeatureSource { ServiceId = "test-svc", LayerId = 0 },
                TimeFilter = new FeatureTimeFilter
                {
                    Start = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero)
                },
            }));

        Assert.Contains("time filters", ex.Message, StringComparison.OrdinalIgnoreCase);
        // The throw message now points the caller at the capability flag / gateway
        // so a GP tool can pick a time-capable provider instead of catching this.
        Assert.Contains("QueryCapabilities.SupportsTimeFilter", ex.Message, StringComparison.Ordinal);
        Assert.Contains("IHonuaFeatureGateway", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void QueryCapabilities_AdvertiseGrpcFacetSupport()
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        var client = new HonuaGrpcClient(mockClient.Object);

        var caps = ((IHonuaFeatureQueryClient)client).QueryCapabilities;

        // The server rejects every aggregate facet over gRPC; the flags let a caller
        // route those queries elsewhere instead of failing at run time.
        Assert.False(caps.SupportsTimeFilter);
        Assert.False(caps.SupportsHaving);
        Assert.False(caps.SupportsStatistics);
        Assert.False(caps.SupportsGroupBy);
        Assert.NotNull(caps.UnsupportedReason);
    }

    [Fact]
    public async Task QueryAsync_SharedAbstraction_UnsupportedHavingThrowsWithRoutingGuidance()
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        var client = new HonuaGrpcClient(mockClient.Object);

        var ex = await Assert.ThrowsAsync<NotSupportedException>(
            () => ((IHonuaFeatureQueryClient)client).QueryAsync(new FeatureQueryRequest
            {
                Source = new FeatureSource { ServiceId = "test-svc", LayerId = 0 },
                GroupBy = new[] { "category" },
                Having = "COUNT(*) > 5",
            }));

        Assert.Contains("QueryCapabilities.SupportsHaving", ex.Message, StringComparison.Ordinal);
        Assert.Contains("IHonuaFeatureGateway", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task QueryAsync_SharedAbstraction_Crs84MapsToWkid4326()
    {
        Proto.QueryFeaturesRequest? capturedRequest = null;
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.QueryFeaturesRequest, Metadata, DateTime?, CancellationToken>((req, _, _, _) => capturedRequest = req)
            .Returns(CreateAsyncUnaryCall(new Proto.QueryFeaturesResponse()));

        var client = new HonuaGrpcClient(mockClient.Object);

        await ((IHonuaFeatureQueryClient)client).QueryAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { ServiceId = "test-svc", LayerId = 0 },
            Bbox = new FeatureBoundingBox
            {
                MinX = -118,
                MinY = 33,
                MaxX = -117,
                MaxY = 34,
                Crs = "http://www.opengis.net/def/crs/OGC/1.3/CRS84"
            },
            OutputCrs = "http://www.opengis.net/def/crs/OGC/1.3/CRS84",
        });

        Assert.NotNull(capturedRequest);
        Assert.Equal(4326, capturedRequest.OutSr.Wkid);
        Assert.Equal(4326, capturedRequest.SpatialFilter.SpatialReference.Wkid);
    }

    [Fact]
    public async Task QueryAsync_SharedAbstraction_MapsExplicitSpatialFilter()
    {
        Proto.QueryFeaturesRequest? capturedRequest = null;
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.QueryFeaturesRequest, Metadata, DateTime?, CancellationToken>((req, _, _, _) => capturedRequest = req)
            .Returns(CreateAsyncUnaryCall(new Proto.QueryFeaturesResponse()));

        var client = new HonuaGrpcClient(mockClient.Object);

        await ((IHonuaFeatureQueryClient)client).QueryAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { ServiceId = "test-svc", LayerId = 0 },
            SpatialFilter = new FeatureSpatialFilter
            {
                Geometry = JsonSerializer.SerializeToElement(new { x = -118.0, y = 34.0 }),
                GeometryType = FeatureSpatialGeometryType.Point,
                Crs = "EPSG:4326",
                Relationship = FeatureSpatialRelationship.Within
            }
        });

        Assert.NotNull(capturedRequest);
        Assert.NotNull(capturedRequest.SpatialFilter);
        Assert.Equal(Proto.SpatialRelationship.Within, capturedRequest.SpatialFilter.SpatialRelationship);
        Assert.Equal(4326, capturedRequest.SpatialFilter.SpatialReference.Wkid);
        Assert.Equal(Proto.Geometry.ShapeOneofCase.Point, capturedRequest.SpatialFilter.Geometry.ShapeCase);
        Assert.Equal(-118.0, capturedRequest.SpatialFilter.Geometry.Point.X);
        Assert.Equal(34.0, capturedRequest.SpatialFilter.Geometry.Point.Y);
    }

    [Fact]
    public async Task Source_QueryAll_UsesUnaryResponsesForIdsExtentAndZeroCount()
    {
        var offsets = new List<long>();
        var source = CreateUnarySource(request =>
        {
            if (request.ReturnExtentOnly)
            {
                return new Proto.QueryFeaturesResponse { Extent = new Proto.Extent { Xmin = 1, Xmax = 2 } };
            }

            if (request.ReturnCountOnly)
            {
                return new Proto.QueryFeaturesResponse { Count = 0 };
            }

            Assert.True(request.ReturnIdsOnly);
            offsets.Add(request.ResultOffsetLong);
            var first = request.ResultOffsetLong == 1;
            var response = new Proto.QueryFeaturesResponse { ExceededTransferLimit = first };
            response.ObjectIds.AddRange(first ? [2L, 3L] : [4L, 5L]);
            return response;
        });

        var ids = await source.QueryAllAsync(new SourceQuery { ReturnIdsOnly = true, Offset = 1, Limit = 3 });
        var extent = await source.QueryAllAsync(new SourceQuery { ReturnExtentOnly = true });
        var count = await source.QueryAllAsync(new SourceQuery { ReturnCountOnly = true });

        Assert.Equal([1L, 3L], offsets);
        Assert.Equal([2L, 3L, 4L], ids.ObjectIds);
        Assert.True(ids.HasMoreResults);
        Assert.Equal(1, extent.Extent?.MinX);
        Assert.Equal(0, count.NumberMatched);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("repeated")]
    public async Task Source_QueryAll_StopsWhenGrpcIdsDoNotAdvance(string mode)
    {
        var response = new Proto.QueryFeaturesResponse { ExceededTransferLimit = true };
        if (mode == "repeated")
        {
            response.ObjectIds.Add(1);
        }

        var source = CreateUnarySource(_ => response);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => source.QueryAllAsync(new SourceQuery { ReturnIdsOnly = true }));
    }

    private static HonuaSource CreateUnarySource(Func<Proto.QueryFeaturesRequest, Proto.QueryFeaturesResponse> respond)
    {
        var client = new Mock<Proto.FeatureService.FeatureServiceClient>();
        client.Setup(c => c.QueryFeaturesAsync(
            It.IsAny<Proto.QueryFeaturesRequest>(), It.IsAny<Metadata>(),
            It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns((Proto.QueryFeaturesRequest request, Metadata _, DateTime? _, CancellationToken _) =>
                CreateAsyncUnaryCall(respond(request)));
        return new HonuaSource(new SourceDescriptor
        {
            Id = "parks/0",
            Protocol = FeatureProtocolIds.Grpc,
            Locator = new SourceLocator { ServiceId = "parks", LayerId = 0 }
        }, new HonuaGrpcClient(client.Object));
    }

    [Fact]
    public async Task HonuaSourceFacade_QueriesGrpcClientAndExposesNativeProtocol()
    {
        Proto.QueryFeaturesRequest? capturedRequest = null;
        var protoResponse = new Proto.QueryFeaturesResponse();
        protoResponse.Features.Add(new Proto.Feature { Id = 42 });

        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.QueryFeaturesRequest, Metadata, DateTime?, CancellationToken>((req, _, _, _) => capturedRequest = req)
            .Returns(CreateAsyncUnaryCall(protoResponse));

        var client = new HonuaGrpcClient(mockClient.Object);
        var source = new HonuaSource(
            new SourceDescriptor
            {
                Id = "parks",
                Protocol = FeatureProtocolIds.Grpc,
                Locator = new SourceLocator { ServiceId = "svc", LayerId = 3 }
            },
            client,
            client,
            client);

        var query = new SourceQuery { Where = "1=1", Limit = 10 };
        var result = await source.QueryAsync(query);

        Assert.NotNull(capturedRequest);
        Assert.Equal("svc", capturedRequest.ServiceId);
        Assert.Equal(3, capturedRequest.LayerId);
        Assert.Equal("1=1", capturedRequest.Where);
        Assert.Equal(10, capturedRequest.ResultRecordCountLong);
        Assert.Equal("grpc", result.ProviderName);
        Assert.Equal("42", Assert.Single(result.Features).Id);
        Assert.Contains(FeatureCapabilities.ApplyEdits, source.Capabilities);
        Assert.Same(client, source.Protocol<HonuaGrpcClient>());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("outbox-42")]
    public async Task SharedEdits_DelegateToGrpcApplyEdits(string? replayKey)
    {
        Proto.ApplyEditsRequest? capturedRequest = null;
        var protoResponse = new Proto.ApplyEditsResponse
        {
            Error = null,
        };
        protoResponse.AddResults.Add(new Proto.EditResult { ObjectId = 101, Success = true });
        protoResponse.UpdateResults.Add(new Proto.EditResult
        {
            ObjectId = 102,
            Success = false,
            Error = new Proto.ErrorDetail { Code = 400, Message = "Update rejected" }
        });
        protoResponse.DeleteResults.Add(new Proto.EditResult { ObjectId = 103, Success = true });

        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        mockClient
            .Setup(c => c.ApplyEditsAsync(
                It.IsAny<Proto.ApplyEditsRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.ApplyEditsRequest, Metadata, DateTime?, CancellationToken>(
                (req, _, _, _) => capturedRequest = req)
            .Returns(CreateAsyncUnaryCall(protoResponse));
        SetupWgs84Layer(mockClient);

        var client = new HonuaGrpcClient(mockClient.Object);

        var request = new FeatureEditRequest
        {
            Source = new FeatureSource { ServiceId = "parks", LayerId = 2 },
            Adds =
            [
                new FeatureEditFeature
                {
                    Attributes = new Dictionary<string, JsonElement>
                    {
                        ["name"] = JsonValue("New Park"),
                        ["active"] = JsonValue(true),
                        ["visitors"] = JsonValue(12),
                    },
                    Geometry = JsonObject("""{"x":1.25,"y":2.5,"spatialReference":{"wkid":4326}}"""),
                }
            ],
            Updates =
            [
                new FeatureEditFeature
                {
                    Id = "77",
                    Attributes = new Dictionary<string, JsonElement>
                    {
                        ["name"] = JsonValue("Renamed Park"),
                    },
                }
            ],
            DeleteObjectIds = [88],
            DeleteIds = ["89"],
            RollbackOnFailure = true,
            ForceWrite = true,
        };
        var response = replayKey is null
            ? await ((IHonuaFeatureEditClient)client).ApplyEditsAsync(request)
            : await client.ApplyIdempotentEditsAsync(request, replayKey);

        Assert.NotNull(capturedRequest);
        Assert.Equal(replayKey ?? string.Empty, capturedRequest.IdempotencyKey);
        Assert.Equal("parks", capturedRequest.ServiceId);
        Assert.Equal(2, capturedRequest.LayerId);
        Assert.True(capturedRequest.RollbackOnFailure);
        Assert.True(capturedRequest.ForceWrite);
        Assert.Single(capturedRequest.Adds);
        Assert.Equal("New Park", capturedRequest.Adds[0].Attributes["name"].StringValue);
        Assert.True(capturedRequest.Adds[0].Attributes["active"].BoolValue);
        Assert.Equal(12, capturedRequest.Adds[0].Attributes["visitors"].Int64Value);
        Assert.Equal(Proto.Geometry.ShapeOneofCase.Point, capturedRequest.Adds[0].Geometry.ShapeCase);
        Assert.Single(capturedRequest.Updates);
        Assert.Equal(77, capturedRequest.Updates[0].Id);
        Assert.Equal([88L, 89L], capturedRequest.Deletes);

        Assert.Equal("grpc", response.ProviderName);
        Assert.False(response.Succeeded);
        Assert.Equal(101, response.AddResults[0].ObjectId);
        Assert.True(response.AddResults[0].Succeeded);
        Assert.Equal(102, response.UpdateResults[0].ObjectId);
        Assert.False(response.UpdateResults[0].Succeeded);
        Assert.Equal(400, response.UpdateResults[0].Error?.Code);
        Assert.Equal("Update rejected", response.UpdateResults[0].Error?.Message);
        Assert.Equal(103, response.DeleteResults[0].ObjectId);
    }

    [Fact]
    public async Task ApplyEditsAsync_SharedAbstraction_NonNumericUpdateId_Throws()
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        var client = new HonuaGrpcClient(mockClient.Object);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            ((IHonuaFeatureEditClient)client).ApplyEditsAsync(new FeatureEditRequest
            {
                Source = new FeatureSource { ServiceId = "parks", LayerId = 2 },
                Updates =
                [
                    new FeatureEditFeature { Id = "abc" }
                ],
            }));

        Assert.Contains("numeric", ex.Message);
    }

    [Fact]
    public void AddHonuaGrpc_RegistersSharedEditClient()
    {
        var services = new ServiceCollection();
        services.AddHonuaGrpc(options => options.BaseAddress = new Uri("http://localhost:5000"));

        using var provider = services.BuildServiceProvider();
        var grpcClient = provider.GetRequiredService<IHonuaGrpcClient>();
        var featureClient = provider.GetRequiredService<IHonuaGrpcFeatureClient>();
        var descriptorClient = provider.GetRequiredService<IHonuaFeatureDescriptorClient>();
        var editClient = Assert.Single(provider.GetServices<IHonuaFeatureEditClient>());
        var attachmentClient = Assert.Single(provider.GetServices<IHonuaFeatureAttachmentClient>());

        Assert.Same(grpcClient, featureClient);
        Assert.Same(grpcClient, descriptorClient);
        Assert.Same(grpcClient, editClient);
        Assert.Same(grpcClient, attachmentClient);
        Assert.Equal("grpc", editClient.ProviderName);
        Assert.True(editClient.EditCapabilities.SupportsAdds);
        Assert.True(editClient.EditCapabilities.SupportsUpdates);
        Assert.False(editClient.EditCapabilities.SupportsPatches);
        Assert.True(editClient.EditCapabilities.SupportsDeletes);
        Assert.Equal("grpc", attachmentClient.ProviderName);
        Assert.True(attachmentClient.AttachmentCapabilities.SupportsList);
        Assert.False(attachmentClient.AttachmentCapabilities.SupportsDownload);
        Assert.True(attachmentClient.AttachmentCapabilities.SupportsAdd);
        Assert.True(attachmentClient.AttachmentCapabilities.SupportsUpdate);
        Assert.True(attachmentClient.AttachmentCapabilities.SupportsDelete);
        Assert.Null(attachmentClient.AttachmentCapabilities.UnsupportedReason);
    }

    [Fact]
    public async Task QueryFeaturesStreamAsync_YieldsPagesAndStopsOnLastPage()
    {
        var page1 = new Proto.FeaturePage
        {
            ObjectIdFieldName = "FID",
            IsLastPage = false,
        };
        var feature1 = new Proto.Feature { Id = 1 };
        page1.Features.Add(feature1);

        var page2 = new Proto.FeaturePage
        {
            IsLastPage = true,
        };
        var feature2 = new Proto.Feature { Id = 2 };
        page2.Features.Add(feature2);

        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        mockClient
            .Setup(c => c.QueryFeaturesStream(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(CreateAsyncServerStreamingCall([page1, page2]));

        var client = new HonuaGrpcClient(mockClient.Object);
        var request = new Models.QueryFeaturesRequest
        {
            ServiceId = "test-svc",
            LayerId = 0,
        };

        var pages = new List<Models.FeaturePage>();
        await foreach (var page in client.QueryFeaturesStreamAsync(request))
        {
            pages.Add(page);
        }

        Assert.Equal(2, pages.Count);
        Assert.Equal("FID", pages[0].ObjectIdFieldName);
        Assert.False(pages[0].IsLastPage);
        Assert.True(pages[1].IsLastPage);
        Assert.Equal(1L, pages[0].Features[0].Id);
        Assert.Equal(2L, pages[1].Features[0].Id);
    }

    [Fact]
    public async Task QueryFeaturesAsync_RpcException_WrappedInHonuaGrpcException()
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Throws(new RpcException(new Status(StatusCode.NotFound, "Layer not found")));

        var client = new HonuaGrpcClient(mockClient.Object);
        var request = new Models.QueryFeaturesRequest
        {
            ServiceId = "test-svc",
            LayerId = 999,
        };

        var ex = await Assert.ThrowsAsync<HonuaGrpcException>(() => client.QueryFeaturesAsync(request));

        Assert.Equal(StatusCode.NotFound, ex.StatusCode);
        Assert.Contains("Layer not found", ex.Message);
    }

    [Fact]
    public async Task QueryFeaturesAsync_RpcException_RetainsInitialResponseMetadata()
    {
        var rpcException = new RpcException(
            new Status(StatusCode.Unavailable, "Layer unavailable"),
            new Metadata { { "honua-error-code", "server_busy" } });
        var initialMetadata = new Metadata
        {
            { "x-correlation-id", "request-123" },
            { "honua-error-kind", "unavailable" }
        };

        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(CreateFaultedAsyncUnaryCall<Proto.QueryFeaturesResponse>(rpcException, initialMetadata));

        var client = new HonuaGrpcClient(mockClient.Object);

        var ex = await Assert.ThrowsAsync<HonuaGrpcException>(() => client.QueryFeaturesAsync(
            new Models.QueryFeaturesRequest { ServiceId = "test-svc", LayerId = 0 }));

        Assert.Equal("request-123", ex.FailureReceipt?.CorrelationId);
        Assert.Equal("server_busy", ex.FailureReceipt?.Code);
        Assert.Equal("unavailable", ex.FailureReceipt?.ProtocolMetadata.Initial["honua-error-kind"][0]);
    }

    [Fact]
    public async Task QueryFeaturesStreamAsync_RpcException_WrappedInHonuaGrpcException()
    {
        var rpcException = new RpcException(new Status(StatusCode.Unavailable, "Stream unavailable"));

        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        mockClient
            .Setup(c => c.QueryFeaturesStream(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(CreateFaultedAsyncServerStreamingCall<Proto.FeaturePage>(rpcException));

        var client = new HonuaGrpcClient(mockClient.Object);
        var request = new Models.QueryFeaturesRequest
        {
            ServiceId = "test-svc",
            LayerId = 0,
        };

        async Task Run()
        {
            await foreach (var _ in client.QueryFeaturesStreamAsync(request))
            {
            }
        }

        var ex = await Assert.ThrowsAsync<HonuaGrpcException>(Run);

        Assert.Equal(StatusCode.Unavailable, ex.StatusCode);
        Assert.Contains("Stream unavailable", ex.Message);
    }

    [Fact]
    public async Task QueryFeaturesStreamAsync_RpcException_RetainsInitialResponseMetadata()
    {
        var rpcException = new RpcException(new Status(StatusCode.Unavailable, "Stream unavailable"));
        var initialMetadata = new Metadata { { "x-request-id", "stream-123" } };
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        mockClient
            .Setup(c => c.QueryFeaturesStream(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(CreateFaultedAsyncServerStreamingCall<Proto.FeaturePage>(rpcException, initialMetadata));

        var client = new HonuaGrpcClient(mockClient.Object);

        var itemCount = 0;
        async Task Run()
        {
            await foreach (var _ in client.QueryFeaturesStreamAsync(new Models.QueryFeaturesRequest
            {
                ServiceId = "test-svc",
                LayerId = 0
            }))
            {
                itemCount++;
            }
        }

        var ex = await Assert.ThrowsAsync<HonuaGrpcException>(Run);

        Assert.Equal(0, itemCount);
        Assert.Equal("stream-123", ex.FailureReceipt?.CorrelationId);
    }

    [Fact]
    public async Task Metadata_IncludesApiKey_WhenConfigured()
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        Metadata? capturedMetadata = null;

        var protoResponse = new Proto.QueryFeaturesResponse();
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.QueryFeaturesRequest, Metadata, DateTime?, CancellationToken>(
                (_, metadata, _, _) => capturedMetadata = metadata)
            .Returns(CreateAsyncUnaryCall(protoResponse));

        var metadata = new Metadata { { "x-api-key", "my-key" } };
        var client = new HonuaGrpcClient(mockClient.Object, metadata);

        await client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "svc", LayerId = 0 });

        Assert.NotNull(capturedMetadata);
        var apiKeyEntry = capturedMetadata!.FirstOrDefault(e => e.Key == "x-api-key");
        Assert.NotNull(apiKeyEntry);
        Assert.Equal("my-key", apiKeyEntry.Value);
    }

    [Fact]
    public async Task Metadata_IncludesBearerToken_WhenConfigured()
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        Metadata? capturedMetadata = null;

        var protoResponse = new Proto.QueryFeaturesResponse();
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.QueryFeaturesRequest, Metadata, DateTime?, CancellationToken>(
                (_, metadata, _, _) => capturedMetadata = metadata)
            .Returns(CreateAsyncUnaryCall(protoResponse));

        var metadata = new Metadata { { "authorization", "Bearer my-token" } };
        var client = new HonuaGrpcClient(mockClient.Object, metadata);

        await client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "svc", LayerId = 0 });

        Assert.NotNull(capturedMetadata);
        var authEntry = capturedMetadata!.FirstOrDefault(e => e.Key == "authorization");
        Assert.NotNull(authEntry);
        Assert.Equal("Bearer my-token", authEntry.Value);
    }

    [Fact]
    public async Task Metadata_IncludesStaticCredentials_WhenConfiguredInOptions()
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        Metadata? capturedMetadata = null;

        var protoResponse = new Proto.QueryFeaturesResponse();
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.QueryFeaturesRequest, Metadata, DateTime?, CancellationToken>(
                (_, metadata, _, _) => capturedMetadata = metadata)
            .Returns(CreateAsyncUnaryCall(protoResponse));

        var client = new HonuaGrpcClient(mockClient.Object, new HonuaGrpcClientOptions
        {
            EnableCompressionNegotiation = false,
            ApiKey = "my-key",
            BearerToken = "my-token"
        });

        await client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "svc", LayerId = 0 });

        Assert.NotNull(capturedMetadata);
        Assert.Equal("my-key", GetMetadataValue(capturedMetadata!, "x-api-key"));
        Assert.Equal("Bearer my-token", GetMetadataValue(capturedMetadata!, "authorization"));
    }

    [Fact]
    public async Task Metadata_UsesCredentialProvidersPerCall()
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        var capturedMetadata = new List<Metadata>();
        var apiKeyCalls = 0;
        var bearerTokenCalls = 0;

        var protoResponse = new Proto.QueryFeaturesResponse();
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.QueryFeaturesRequest, Metadata, DateTime?, CancellationToken>(
                (_, metadata, _, _) => capturedMetadata.Add(metadata))
            .Returns(CreateAsyncUnaryCall(protoResponse));

        var client = new HonuaGrpcClient(mockClient.Object, new HonuaGrpcClientOptions
        {
            EnableCompressionNegotiation = false,
            ApiKeyProvider = _ => Task.FromResult<string?>($"grpc-key-{++apiKeyCalls}"),
            BearerTokenProvider = _ => Task.FromResult<string?>($"grpc-token-{++bearerTokenCalls}")
        });

        await client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "svc", LayerId = 0 });
        await client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "svc", LayerId = 0 });

        Assert.Collection(
            capturedMetadata,
            first =>
            {
                Assert.Equal("grpc-key-1", GetMetadataValue(first, "x-api-key"));
                Assert.Equal("Bearer grpc-token-1", GetMetadataValue(first, "authorization"));
            },
            second =>
            {
                Assert.Equal("grpc-key-2", GetMetadataValue(second, "x-api-key"));
                Assert.Equal("Bearer grpc-token-2", GetMetadataValue(second, "authorization"));
            });
    }

    [Fact]
    public async Task Metadata_UsesAccessTokenProviderContextAndDiagnostics()
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        Metadata? capturedMetadata = null;
        HonuaAuthenticationRequest? providerRequest = null;
        HonuaAuthenticationDiagnostic? diagnostic = null;

        var protoResponse = new Proto.QueryFeaturesResponse();
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.QueryFeaturesRequest, Metadata, DateTime?, CancellationToken>(
                (_, metadata, _, _) => capturedMetadata = metadata)
            .Returns(CreateAsyncUnaryCall(protoResponse));

        var client = new HonuaGrpcClient(mockClient.Object, new HonuaGrpcClientOptions
        {
            EnableCompressionNegotiation = false,
            AccessTokenProvider = new DelegateAccessTokenProvider(request =>
            {
                providerRequest = request;
                return new HonuaAccessToken { Token = "grpc-access" };
            }),
            AuthenticationScopes = ["features.read"],
            AuthenticationAudience = "honua-grpc",
            AuthenticationDiagnostics = (authDiagnostic, _) =>
            {
                diagnostic = authDiagnostic;
                return ValueTask.CompletedTask;
            }
        });

        await client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "svc", LayerId = 0 });

        Assert.NotNull(capturedMetadata);
        Assert.Equal("Bearer grpc-access", GetMetadataValue(capturedMetadata!, "authorization"));
        Assert.NotNull(providerRequest);
        Assert.Equal(HonuaAuthenticationTransport.Grpc, providerRequest!.Transport);
        Assert.Equal("grpc", providerRequest.ServiceName);
        Assert.Equal("QueryFeatures", providerRequest.Method);
        Assert.Equal(["features.read"], providerRequest.Scopes);
        Assert.Equal("honua-grpc", providerRequest.Audience);
        Assert.NotNull(diagnostic);
        Assert.Equal(HonuaAuthenticationSupport.CredentialAppliedEvent, diagnostic!.EventName);
        Assert.Equal("present", diagnostic.Attributes["authorization"]);
    }

    [Fact]
    public async Task Metadata_ProviderReturningNullOrEmpty_OmitsCredentials()
    {
        var mockClient = new Mock<Proto.FeatureService.FeatureServiceClient>();
        Metadata? capturedMetadata = null;

        var protoResponse = new Proto.QueryFeaturesResponse();
        mockClient
            .Setup(c => c.QueryFeaturesAsync(
                It.IsAny<Proto.QueryFeaturesRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Callback<Proto.QueryFeaturesRequest, Metadata, DateTime?, CancellationToken>(
                (_, metadata, _, _) => capturedMetadata = metadata)
            .Returns(CreateAsyncUnaryCall(protoResponse));

        var client = new HonuaGrpcClient(mockClient.Object, new HonuaGrpcClientOptions
        {
            EnableCompressionNegotiation = false,
            ApiKey = "fallback-key",
            BearerToken = "fallback-token",
            ApiKeyProvider = _ => Task.FromResult<string?>(null),
            BearerTokenProvider = _ => Task.FromResult<string?>(string.Empty)
        });

        await client.QueryFeaturesAsync(new Models.QueryFeaturesRequest { ServiceId = "svc", LayerId = 0 });

        Assert.NotNull(capturedMetadata);
        Assert.Null(GetMetadataValue(capturedMetadata!, "x-api-key"));
        Assert.Null(GetMetadataValue(capturedMetadata!, "authorization"));
    }

    [Fact]
    public void Constructor_WithCredentialsAndRemoteHttpAddress_Throws()
    {
        var options = Options.Create(new HonuaGrpcClientOptions
        {
            BaseAddress = new Uri("http://example.com:5000"),
            ApiKey = "my-key"
        });

        var ex = Assert.Throws<Honua.Sdk.Abstractions.HonuaConfigurationException>(() => new HonuaGrpcClient(options));
        Assert.Contains("Refusing to send gRPC credentials over an insecure connection", ex.Message);
    }

    [Fact]
    public void Constructor_WithCredentialProviderAndRemoteHttpAddress_Throws()
    {
        var options = Options.Create(new HonuaGrpcClientOptions
        {
            BaseAddress = new Uri("http://example.com:5000"),
            BearerTokenProvider = _ => Task.FromResult<string?>("my-token")
        });

        var ex = Assert.Throws<Honua.Sdk.Abstractions.HonuaConfigurationException>(() => new HonuaGrpcClient(options));
        Assert.Contains("Refusing to send gRPC credentials over an insecure connection", ex.Message);
    }

    [Fact]
    public void ChannelConstructor_WithCredentialProviderAndRemoteHttpAddress_Throws()
    {
        using var channel = GrpcChannel.ForAddress("http://example.com:5000");
        var options = new HonuaGrpcClientOptions
        {
            BearerTokenProvider = _ => Task.FromResult<string?>("my-token")
        };

        var ex = Assert.Throws<Honua.Sdk.Abstractions.HonuaConfigurationException>(() => new HonuaGrpcClient(channel, options));
        Assert.Contains("Refusing to send gRPC credentials", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ChannelConstructor_WithCredentialsAndSpoofedHttpsBaseAddress_StillFailsClosed()
    {
        using var channel = GrpcChannel.ForAddress("http://example.com:5000");
        var options = new HonuaGrpcClientOptions
        {
            BaseAddress = new Uri("https://example.com:5000"),
            ApiKey = "my-key"
        };

        Assert.Throws<Honua.Sdk.Abstractions.HonuaConfigurationException>(() => new HonuaGrpcClient(channel, options));
        Assert.Throws<Honua.Sdk.Abstractions.HonuaConfigurationException>(() => new HonuaProcessGrpcClient(channel, options));
    }

    [Fact]
    public void ChannelConstructor_WithoutOptionCredentialsAndRemoteHttpsChannel_DoesNotThrow()
    {
        using var channel = GrpcChannel.ForAddress("https://example.com:5001");

        using var client = new HonuaGrpcClient(channel);
        using var processClient = new HonuaProcessGrpcClient(channel);
    }

    [Fact]
    public void ChannelConstructor_WithCredentialProviderAndLoopbackHttpAddress_DoesNotThrow()
    {
        using var channel = GrpcChannel.ForAddress("http://localhost:5000");
        var options = new HonuaGrpcClientOptions
        {
            ApiKeyProvider = _ => Task.FromResult<string?>("my-key")
        };

        using var client = new HonuaGrpcClient(channel, options);
    }

    [Fact]
    public void Constructor_WithCredentialsAndLoopbackHttpAddress_DoesNotThrow()
    {
        var options = Options.Create(new HonuaGrpcClientOptions
        {
            BaseAddress = new Uri("http://localhost:5000"),
            BearerToken = "my-token"
        });

        using var client = new HonuaGrpcClient(options);
    }

    [Fact]
    public void HonuaGrpcException_ContainsStatusCode()
    {
        var ex = new HonuaGrpcException(StatusCode.PermissionDenied, "Access denied");

        Assert.Equal(StatusCode.PermissionDenied, ex.StatusCode);
        Assert.Contains("PermissionDenied", ex.Message);
        Assert.Contains("Access denied", ex.Message);
    }

    private static void SetupWgs84Layer(Mock<Proto.FeatureService.FeatureServiceClient> mockClient)
        => mockClient
            .Setup(c => c.DescribeLayerAsync(
                It.IsAny<Proto.DescribeLayerRequest>(),
                It.IsAny<Metadata>(),
                It.IsAny<DateTime?>(),
                It.IsAny<CancellationToken>()))
            .Returns(CreateAsyncUnaryCall(new Proto.DescribeLayerResponse
            {
                Layer = new Proto.LayerDescriptor { SpatialReference = new Proto.SpatialReference { Wkid = 4326 } },
            }));

    private static AsyncUnaryCall<T> CreateAsyncUnaryCall<T>(T response)
    {
        return new AsyncUnaryCall<T>(
            Task.FromResult(response),
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            () => { });
    }

    private static AsyncUnaryCall<T> CreateFaultedAsyncUnaryCall<T>(RpcException exception, Metadata initialMetadata)
        => new(
            Task.FromException<T>(exception),
            Task.FromResult(initialMetadata),
            () => exception.Status,
            () => exception.Trailers,
            () => { });

    private static string? GetMetadataValue(Metadata metadata, string key)
        => metadata.FirstOrDefault(entry => entry.Key == key)?.Value;

    private static JsonElement JsonValue<T>(T value)
        => JsonSerializer.SerializeToElement(value);

    private static JsonElement JsonObject(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private static AsyncServerStreamingCall<T> CreateAsyncServerStreamingCall<T>(IEnumerable<T> responses)
    {
        var stream = new TestAsyncStreamReader<T>(responses);
        return new AsyncServerStreamingCall<T>(
            stream,
            Task.FromResult(new Metadata()),
            () => Status.DefaultSuccess,
            () => new Metadata(),
            () => { });
    }

    private static AsyncServerStreamingCall<T> CreateFaultedAsyncServerStreamingCall<T>(RpcException exception, Metadata? initialMetadata = null)
    {
        var stream = new ThrowingAsyncStreamReader<T>(exception);
        return new AsyncServerStreamingCall<T>(
            stream,
            Task.FromResult(initialMetadata ?? new Metadata()),
            () => exception.Status,
            () => new Metadata(),
            () => { });
    }

    private sealed class TestAsyncStreamReader<T> : IAsyncStreamReader<T>
    {
        private readonly IEnumerator<T> _enumerator;

        public TestAsyncStreamReader(IEnumerable<T> items)
        {
            _enumerator = items.GetEnumerator();
        }

        public T Current => _enumerator.Current;

        public Task<bool> MoveNext(CancellationToken cancellationToken)
        {
            return Task.FromResult(_enumerator.MoveNext());
        }
    }

    private sealed class ThrowingAsyncStreamReader<T>(RpcException exception) : IAsyncStreamReader<T>
    {
        public T Current => default!;

        public Task<bool> MoveNext(CancellationToken cancellationToken)
            => Task.FromException<bool>(exception);
    }

    private sealed class DelegateAccessTokenProvider : IHonuaAccessTokenProvider
    {
        private readonly Func<HonuaAuthenticationRequest, HonuaAccessToken?> _provider;

        public DelegateAccessTokenProvider(Func<HonuaAuthenticationRequest, HonuaAccessToken?> provider)
            => _provider = provider;

        public ValueTask<HonuaAccessToken?> GetAccessTokenAsync(
            HonuaAuthenticationRequest request,
            CancellationToken cancellationToken = default)
            => ValueTask.FromResult(_provider(request));
    }
}
