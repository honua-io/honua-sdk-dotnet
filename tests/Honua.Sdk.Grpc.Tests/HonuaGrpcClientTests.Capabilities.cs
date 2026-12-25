// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;
using Honua.Sdk.Abstractions.Features;
using Moq;
using Proto = Geospatial.V1;

namespace Honua.Sdk.Grpc.Tests;

public partial class HonuaGrpcClientTests
{
    [Fact]
    public async Task GetDescriptorAsync_LayerThatDeclaresQueriesOnly_ReportsNothingElse()
    {
        var descriptor = await DiscoverAsync(new Proto.LayerDescriptor
        {
            Capabilities = new Proto.FeatureCapabilities { Query = true, QueryStream = true },
        });

        Assert.Equal(
            Ordered(FeatureCapabilities.Query, FeatureCapabilities.QueryExtent, FeatureCapabilities.QueryObjectIds, FeatureCapabilities.Stream),
            descriptor.Capabilities!);
        var source = new HonuaSource(descriptor, new HonuaGrpcClient(new Mock<Proto.FeatureService.FeatureServiceClient>(MockBehavior.Strict).Object));
        await Assert.ThrowsAsync<NotSupportedException>(
            () => source.ApplyEditsAsync(new FeatureEditRequest { Source = descriptor.ToFeatureSource(), DeleteObjectIds = [1] }));
    }

    [Fact]
    public async Task GetDescriptorAsync_LayerThatDeclaresNoCapability_AllowsNone()
    {
        var descriptor = await DiscoverAsync(new Proto.LayerDescriptor { Capabilities = new Proto.FeatureCapabilities() });

        Assert.Empty(descriptor.Capabilities!);
        var source = new HonuaSource(descriptor, new HonuaGrpcClient(new Mock<Proto.FeatureService.FeatureServiceClient>(MockBehavior.Strict).Object));
        Assert.Empty(source.Capabilities);
        await Assert.ThrowsAsync<NotSupportedException>(() => source.QueryAsync());
    }

    [Fact]
    public async Task QueryAsync_NamedVersion_IsRefused()
    {
        var client = new HonuaGrpcClient(new Mock<Proto.FeatureService.FeatureServiceClient>(MockBehavior.Strict).Object);

        await Assert.ThrowsAsync<NotSupportedException>(() => client.QueryAsync(
            new FeatureQueryRequest { Source = new FeatureSource { ServiceId = "parcels", LayerId = 0 }, VersionName = "sprint" }));
    }

    [Theory]
    [InlineData(nameof(Proto.FeatureCapabilities.Create), FeatureCapabilities.ApplyEdits)]
    [InlineData(nameof(Proto.FeatureCapabilities.Update), FeatureCapabilities.ApplyEdits)]
    [InlineData(nameof(Proto.FeatureCapabilities.Delete), FeatureCapabilities.ApplyEdits)]
    [InlineData(nameof(Proto.FeatureCapabilities.QueryRelated), FeatureCapabilities.QueryRelated)]
    [InlineData(nameof(Proto.FeatureCapabilities.ListAttachments), FeatureCapabilities.Attachments)]
    [InlineData(nameof(Proto.FeatureCapabilities.UploadAttachments), FeatureCapabilities.Attachments)]
    [InlineData(nameof(Proto.FeatureCapabilities.DeleteAttachments), FeatureCapabilities.Attachments)]
    [InlineData(nameof(Proto.FeatureCapabilities.QueryStream), FeatureCapabilities.Stream)]
    public async Task GetDescriptorAsync_OneDeclaredCapability_IsTheOnlyOneReported(string declared, string expected)
    {
        var capabilities = new Proto.FeatureCapabilities();
        typeof(Proto.FeatureCapabilities).GetProperty(declared)!.SetValue(capabilities, true);

        var descriptor = await DiscoverAsync(new Proto.LayerDescriptor { Capabilities = capabilities });

        Assert.Equal([expected], descriptor.Capabilities!);
    }

    [Fact]
    public async Task GetDescriptorAsync_LayerWithADeclaredRelationship_ReportsRelatedRecords()
    {
        var descriptor = await DiscoverAsync(new Proto.LayerDescriptor
        {
            Capabilities = new Proto.FeatureCapabilities { Query = true },
            Relationships = { new Proto.RelationshipDescriptor { RelationshipId = 7, RelatedLayerId = 3 } },
        });

        Assert.Contains(FeatureCapabilities.QueryRelated, descriptor.Capabilities!);
    }

    [Fact]
    public async Task GetDescriptorAsync_LayerWithoutDeclaredCapabilities_DoesNotReportEdits()
    {
        var descriptor = await DiscoverAsync(new Proto.LayerDescriptor());

        Assert.Contains(FeatureCapabilities.Query, descriptor.Capabilities!);
        Assert.DoesNotContain(FeatureCapabilities.ApplyEdits, descriptor.Capabilities!);
        Assert.False(descriptor.Schema!.EditCapabilities!.SupportsAdds);
        Assert.False(descriptor.Schema.AttachmentCapabilities!.SupportsList);
    }

    private static IEnumerable<string> Ordered(params string[] capabilities)
        => FeatureCapabilities.All.Where(capabilities.Contains);

    private static Task<SourceDescriptor> DiscoverAsync(Proto.LayerDescriptor layer)
    {
        var service = new Mock<Proto.FeatureService.FeatureServiceClient>();
        service
            .Setup(client => client.DescribeLayerAsync(
                It.IsAny<Proto.DescribeLayerRequest>(), It.IsAny<Metadata>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .Returns(CreateAsyncUnaryCall(new Proto.DescribeLayerResponse { Layer = layer }));
        return new HonuaGrpcClient(service.Object).GetDescriptorAsync(new SourceDescriptor
        {
            Id = "parcels",
            Protocol = FeatureProtocolIds.Grpc,
            Locator = new SourceLocator { ServiceId = "parcels", LayerId = 0 },
        });
    }
}
