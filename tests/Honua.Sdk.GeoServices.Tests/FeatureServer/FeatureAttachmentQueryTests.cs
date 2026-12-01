// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.Tests.Fixtures;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class FeatureAttachmentQueryTests
{
    private static readonly FeatureAttachmentListRequest Request = new()
    {
        Source = new FeatureSource { ServiceId = "Utilities/Water", LayerId = 3 },
        ObjectId = 42,
    };

    [Fact]
    public async Task LayerQueryRequestsUrlsAndReadsGroupedAndFlatMetadata()
    {
        const string body = """
            {
              "attachmentGroups":[{"objectid":"41","attachmentInfos":[
                {"ID":"2","name":"photo.jpg","contentType":"image/jpeg","size":"17","keywords":"survey",
                 "globalId":"fixture-guid","url":"photos/2"},
                {"attachmentId":3,"parentObjectId":7,"URL":"https://example.org/file"}]}],
              "attachmentInfos":[null,{"id":4}]
            }
            """;
        var client = TestHelpers.CreateFeatureServerClient(request =>
        {
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("/rest/services/Utilities/Water/FeatureServer/3/queryAttachments", request.RequestUri!.AbsolutePath);
            Assert.Contains("objectIds=42", request.RequestUri.Query, StringComparison.Ordinal);
            Assert.Contains("returnUrl=true", request.RequestUri.Query, StringComparison.Ordinal);
            Assert.Contains("f=json", request.RequestUri.Query, StringComparison.Ordinal);
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(body));
        });

        var attachments = await client.QueryAttachmentsAsync(Request);

        Assert.All(attachments, info => Assert.Equal(Request.Source, info.Source));
        Assert.Collection(attachments, first =>
        {
            Assert.Equal(41, first.ParentObjectId);
            Assert.Equal(2, first.AttachmentId);
            Assert.Equal("fixture-guid", first.GlobalId);
            Assert.Equal("photo.jpg", first.Name);
            Assert.Equal("image/jpeg", first.ContentType);
            Assert.Equal(17, first.Size);
            Assert.Equal("survey", first.Keywords);
            Assert.Equal(new Uri("photos/2", UriKind.Relative), first.Url);
        }, second =>
        {
            Assert.Equal(7, second.ParentObjectId);
            Assert.Equal(3, second.AttachmentId);
            Assert.Equal(new Uri("https://example.org/file"), second.Url);
        }, flat =>
        {
            Assert.Equal(Request.ObjectId, flat.ParentObjectId);
            Assert.Equal(4, flat.AttachmentId);
            Assert.Equal(string.Empty, flat.Name);
            Assert.Equal("application/octet-stream", flat.ContentType);
            Assert.Equal(0, flat.Size);
            Assert.Null(flat.Url);
        });
    }

    [Fact]
    public async Task SingleGroupWithMirroredInfosReturnsEachAttachmentOnce()
    {
        const string body = """
            {
              "attachmentGroups":[{"parentObjectId":42,"attachmentInfos":[{"id":1},{"id":2}]}],
              "attachmentInfos":[{"id":1},{"id":2},{"id":1,"parentObjectId":43}]
            }
            """;
        var client = TestHelpers.CreateFeatureServerClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(body)));

        var attachments = await client.QueryAttachmentsAsync(Request);

        Assert.Equal([(42L, 1L), (42L, 2L), (43L, 1L)], attachments.Select(info => (info.ParentObjectId, info.AttachmentId)));
    }

    [Fact]
    public async Task MixedRowsFillMissingFieldsAndPreserveExplicitGroupedValues()
    {
        const string body = """
            {
              "attachmentGroups":[{"parentObjectId":42,"attachmentInfos":[
                {"id":1,"name":"group.jpg","size":0},{"id":2}]}],
              "attachmentInfos":[
                {"id":1,"name":"flat.jpg","size":31,"contentType":"image/jpeg","globalId":"first","url":"photo/1","keywords":"survey"},
                {"id":2,"name":"second.jpg","size":"8"},
                {"id":1,"parentObjectId":43,"name":"other.jpg","size":17}]
            }
            """;
        var client = TestHelpers.CreateFeatureServerClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(body)));

        var result = await client.QueryAttachmentsAsync(Request);

        Assert.Collection(result, first =>
        {
            Assert.Equal("group.jpg", first.Name);
            Assert.Equal(0, first.Size);
            Assert.Equal("image/jpeg", first.ContentType);
            Assert.Equal("first", first.GlobalId);
            Assert.Equal("survey", first.Keywords);
            Assert.Equal(new Uri("photo/1", UriKind.Relative), first.Url);
        }, second =>
        {
            Assert.Equal("second.jpg", second.Name);
            Assert.Equal(8, second.Size);
        }, other =>
        {
            Assert.Equal(43, other.ParentObjectId);
            Assert.Equal("other.jpg", other.Name);
            Assert.Equal(17, other.Size);
        });
    }

    [Fact]
    public async Task RowsWithoutAnIdentityStaySeparateFromEachOtherAndFromZero()
    {
        const string body = """{"attachmentInfos":[{"name":"unknown"},{"id":0,"name":"zero"},{"name":"also unknown"}]}""";
        var client = TestHelpers.CreateFeatureServerClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(body)));

        var result = await client.QueryAttachmentsAsync(Request);

        Assert.Equal(["unknown", "zero", "also unknown"], result.Select(info => info.Name));
    }

    [Theory]
    [InlineData(null, "/gateway/rest/services/Utilities/Water/FeatureServer/3/queryAttachments")]
    [InlineData("https://example.org/", "/rest/services/Utilities/Water/FeatureServer/3/queryAttachments")]
    public async Task QueryResolvesAgainstTheConfiguredServiceRoot(string? rootAddress, string expectedPath)
    {
        using var http = new HttpClient(new MockHttpHandler(request =>
        {
            Assert.Equal(expectedPath, request.RequestUri!.AbsolutePath);
            return Task.FromResult(TestHelpers.CreateRawJsonResponse("{}"));
        }))
        { BaseAddress = new Uri("https://example.org/gateway/") };
        var client = new HonuaFeatureServerClient(http, new HonuaFeatureServerClientOptions
        {
            RootAddress = rootAddress is null ? null : new Uri(rootAddress)
        });

        Assert.Empty(await client.QueryAttachmentsAsync(Request));
    }

    [Theory]
    [InlineData("")]
    [InlineData("""{"attachmentGroups":[]}""")]
    [InlineData("""{"attachmentGroups":[null,{"attachmentInfos":[false]}],"attachmentInfos":{}}""")]
    public async Task EmptyResultProducesNoAttachments(string body)
    {
        var client = TestHelpers.CreateFeatureServerClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(body)));

        Assert.Empty(await client.QueryAttachmentsAsync(Request));
    }

    [Theory]
    [InlineData(HttpStatusCode.MethodNotAllowed, """{"detail":"unsupported"}""", HttpStatusCode.MethodNotAllowed)]
    [InlineData(HttpStatusCode.ServiceUnavailable, """["unavailable"]""", HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.OK, "invalid document", HttpStatusCode.BadGateway)]
    public async Task FailurePreservesStatusAndResponse(HttpStatusCode status, string body, HttpStatusCode expected)
    {
        var client = TestHelpers.CreateFeatureServerClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(body, status)));

        var error = await Assert.ThrowsAsync<HonuaFeatureServerException>(() => client.QueryAttachmentsAsync(Request));

        Assert.Equal(expected, error.StatusCode);
        Assert.Equal(body, error.ResponseBody);
        Assert.NotNull(error.FailureReceipt);
    }
}
