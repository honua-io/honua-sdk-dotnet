// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.Edr;
using Honua.Sdk.OgcFeatures.OData.Internal;
using Honua.Sdk.OgcFeatures.SensorThings;
using Honua.Sdk.OgcFeatures.SensorThings.Models;

namespace Honua.Sdk.OgcFeatures.Tests;

public sealed class OgcProtoAdversarialAuditTests
{
    [Fact]
    public void ODataBatchRead_Unwrap_PreservesContentTypeHeader()
    {
        using var batchResponse = new HttpResponseMessage(HttpStatusCode.OK)
        {
            RequestMessage = new HttpRequestMessage(HttpMethod.Post, "https://example.test/odata/$batch"),
        };
        const string batchBody = """
            {
              "responses": [
                {
                  "id": "1",
                  "status": 200,
                  "headers": {
                    "Content-Type": "application/problem+json",
                    "X-Custom": "ok"
                  },
                  "body": { "title": "Bad", "status": 400 }
                }
              ]
            }
            """;

        using var unwrapped = ODataBatchRead.Unwrap(batchResponse, batchBody);

        Assert.Equal("application/problem+json", unwrapped.Content.Headers.ContentType?.MediaType);
        Assert.True(unwrapped.Headers.TryGetValues("X-Custom", out var custom));
        Assert.Equal("ok", Assert.Single(custom));
    }

    [Fact]
    public async Task SensorThings_EnumerateWithSkip_DoesNotThrowIncompleteOnTotalCount()
    {
        var requests = 0;
        using var http = new HttpClient(new StubHandler(_ =>
        {
            requests++;
            var body = requests == 1
                ? """{"@iot.count":100,"value":[{"@iot.id":61,"name":"t61"}],"@iot.nextLink":"/sta/v1.1/Things?$skip=61"}"""
                : """{"@iot.count":100,"value":[]}""";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        }))
        {
            BaseAddress = new Uri("https://example.test/"),
        };

        var client = new HonuaSensorThingsClient(http);
        var items = new List<StaThing>();
        await foreach (var item in client.EnumerateThingsAsync(new StaQueryOptions { Skip = 60 }))
        {
            items.Add(item);
        }

        Assert.Single(items);
    }

    [Fact]
    public async Task Edr_GetCoverageAsync_OnMalformedJson_ThrowsHonuaHttpException()
    {
        using var http = new HttpClient(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[]", Encoding.UTF8, "application/json"),
        }))
        {
            BaseAddress = new Uri("https://example.test/"),
        };

        var client = new HonuaEdrClient(http);

        await Assert.ThrowsAsync<HonuaHttpException>(() => client.QueryPositionAsync("c1", new Honua.Sdk.OgcFeatures.Edr.Models.EdrPositionRequest { Coords = "POINT(0 0)" }));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(respond(request));
    }
}
