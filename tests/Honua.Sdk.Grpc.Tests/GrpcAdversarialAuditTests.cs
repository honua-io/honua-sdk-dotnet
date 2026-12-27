// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Honua.Sdk.Grpc.Conversion;
using GrpcModels = Honua.Sdk.Grpc.Models;

namespace Honua.Sdk.Grpc.Tests;

public sealed class GrpcAdversarialAuditTests
{
    [Fact]
    public void MobileRequestConverters_ToJsonDocument_WritesBytesAsBase64AndNumericSubtypesAsNumbers()
    {
        var response = new GrpcModels.QueryFeaturesResponse
        {
            ObjectIdFieldName = "OBJECTID",
            Features =
            [
                new GrpcModels.Feature
                {
                    Id = 1,
                    Attributes = new Dictionary<string, object?>
                    {
                        ["blob"] = new byte[] { 1, 2, 3 },
                        ["count"] = (short)7,
                        ["big"] = 42UL,
                        ["when"] = new DateOnly(2026, 12, 26),
                    },
                },
            ],
        };

        using var doc = MobileRequestConverters.ToJsonDocument(response);
        var attrs = doc.RootElement.GetProperty("features")[0].GetProperty("attributes");

        Assert.Equal(JsonValueKind.String, attrs.GetProperty("blob").ValueKind);
        Assert.Equal(Convert.ToBase64String([1, 2, 3]), attrs.GetProperty("blob").GetString());
        Assert.Equal(JsonValueKind.Number, attrs.GetProperty("count").ValueKind);
        Assert.Equal(7, attrs.GetProperty("count").GetInt32());
        Assert.Equal(JsonValueKind.Number, attrs.GetProperty("big").ValueKind);
        Assert.Equal(42UL, attrs.GetProperty("big").GetUInt64());
        Assert.Equal("2026-12-26", attrs.GetProperty("when").GetString());
    }

    [Fact]
    public async Task GrpcHttpErrorHandler_DisposesResponseWhenBodyReadThrows()
    {
        var tracking = new TrackingResponse();
        using var handler = new GrpcHttpErrorHandler { InnerHandler = new StubHandler(tracking) };
        using var invoker = new HttpMessageInvoker(handler);
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://example.test/");

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => invoker.SendAsync(request, new CancellationToken(canceled: true)));
        Assert.True(tracking.Disposed);
    }

    private sealed class TrackingResponse : HttpResponseMessage
    {
        public bool Disposed { get; private set; }

        public TrackingResponse()
            : base(HttpStatusCode.BadRequest)
        {
            Content = new StreamContent(new MemoryStream("{}"u8.ToArray()));
            Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }
    }

    private sealed class StubHandler(HttpResponseMessage response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(response);
    }
}
