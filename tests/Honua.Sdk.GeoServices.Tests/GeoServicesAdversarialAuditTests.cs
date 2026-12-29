// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.Routing;

namespace Honua.Sdk.GeoServices.Tests;

public sealed class GeoServicesAdversarialAuditTests
{
    [Theory]
    [InlineData("\"NaN\"")]
    [InlineData("\"Infinity\"")]
    [InlineData("1e308")]
    public void RoutingResultParser_NonFiniteOrHugeDuration_DoesNotThrow(string minutesJson)
    {
        var json = $$"""
            {
              "routes": {
                "features": [
                  { "attributes": { "Total_TravelTime": {{minutesJson}}, "Total_Kilometers": 1.5 } }
                ]
              }
            }
            """;
        var result = RoutingResultParser.ParseRoute(json);

        Assert.Single(result.Routes);
        Assert.Null(result.Routes[0].TotalTime);
    }

    [Fact]
    public void AttachmentQueryReader_MalformedUrl_DoesNotThrowUriFormatException()
    {
        using var doc = JsonDocument.Parse("""
            {
              "attachmentInfos": [
                { "id": 1, "name": "photo.jpg", "url": "http://[bad" }
              ]
            }
            """);
        var request = new FeatureAttachmentListRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
            ObjectId = 42,
        };

        var attachments = AttachmentQueryReader.Read(doc.RootElement, request);

        Assert.Null(Assert.Single(attachments).Url);
    }
}
