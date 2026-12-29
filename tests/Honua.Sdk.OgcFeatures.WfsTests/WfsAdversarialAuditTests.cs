// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Honua.Sdk.OgcFeatures.WfsTests.Fixtures;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class WfsAdversarialAuditTests
{
    [Fact]
    public async Task GetFeaturesAsync_OnHttp500Json_PreservesStatusAndMessage()
    {
        var client = TestHelpers.CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)
        {
            Content = new StringContent("""{"error":{"message":"boom"}}""", Encoding.UTF8, "application/json"),
        }));

        var ex = await Assert.ThrowsAsync<HonuaOwsException>(
            () => client.GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "honua:parcels" }));

        Assert.Equal(HttpStatusCode.InternalServerError, ex.StatusCode);
        Assert.NotEqual(HonuaFailureKind.InvalidResponse, ex.FailureKind);
    }

    [Fact]
    public async Task GetFeaturesAsync_OnOwsExceptionReportXml_PreservesExceptionCodeAndText()
    {
        const string report = """
            <ows:ExceptionReport xmlns:ows="http://www.opengis.net/ows/1.1" version="2.0.0">
              <ows:Exception exceptionCode="InvalidParameterValue" locator="typeNames">
                <ows:ExceptionText>Unknown feature type</ows:ExceptionText>
              </ows:Exception>
            </ows:ExceptionReport>
            """;
        var client = TestHelpers.CreateClient(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent(report, Encoding.UTF8, "application/xml"),
        }));

        var ex = await Assert.ThrowsAsync<HonuaOwsException>(
            () => client.GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "honua:missing" }));

        Assert.Contains("Unknown feature type", ex.Message, StringComparison.Ordinal);
        Assert.Equal("InvalidParameterValue", ex.ExceptionCode);
    }

    [Fact]
    public void WfsGeoJsonFeatureCollection_MissingFeatures_ThrowsJsonException()
    {
        var collection = new WfsGeoJsonFeatureCollection
        {
            Type = "FeatureCollection",
            Features = null,
        };

        Assert.Throws<JsonException>(() => collection.ToPublicModel());
    }

    [Fact]
    public void WfsGeoJsonFeatureCollection_NumberMatched_UsesInvariantCulture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fi-FI");
            using var doc = JsonDocument.Parse("{\"numberMatched\":\"-1\"}");
            var collection = new WfsGeoJsonFeatureCollection
            {
                Type = "FeatureCollection",
                NumberMatched = doc.RootElement.GetProperty("numberMatched").Clone(),
                Features = [],
            };

            Assert.Equal(-1, collection.ToPublicModel().NumberMatched);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
