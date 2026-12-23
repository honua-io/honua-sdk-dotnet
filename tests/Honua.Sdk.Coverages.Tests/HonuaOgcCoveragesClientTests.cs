// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Net;
using System.Text;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Coverages.Models;
using Xunit;

namespace Honua.Sdk.Coverages.Tests;

public sealed class HonuaOgcCoveragesClientTests
{
    internal const string SampleCollectionJson = """
        {
          "id": "dem-1",
          "title": "Digital Elevation Model",
          "description": "10m DEM",
          "itemType": "coverage",
          "extent": {
            "spatial": {
              "bbox": [[-122.5, 37.7, -122.3, 37.8]],
              "storageCrsBbox": [[544000.0, 4172000.0, 562000.0, 4184000.0]],
              "crs": "http://www.opengis.net/def/crs/OGC/1.3/CRS84"
            },
            "temporal": {
              "interval": [["2026-01-01T00:00:00Z", "2026-06-01T00:00:00Z"]],
              "trs": "http://www.opengis.net/def/uom/ISO-8601/0/Gregorian"
            }
          },
          "links": [
            { "href": "https://honua.test/ogc/coverages/collections/dem-1", "rel": "self", "type": "application/json", "title": "DEM" },
            { "href": "https://honua.test/ogc/coverages/collections/dem-1/coverage", "rel": "http://www.opengis.net/def/rel/ogc/1.0/coverage", "type": "image/tiff; application=geotiff" }
          ],
          "crs": ["http://www.opengis.net/def/crs/EPSG/0/32610", "http://www.opengis.net/def/crs/OGC/1.3/CRS84"],
          "storageCrs": "http://www.opengis.net/def/crs/EPSG/0/32610",
          "grid": {
            "type": "Grid",
            "axisLabels": ["x", "y"],
            "width": 1800,
            "height": 1200,
            "origin": [544000.0, 4184000.0],
            "resolution": [10.0, -10.0]
          },
          "domain": {
            "type": "Grid",
            "axes": {
              "x": { "start": 544000.0, "stop": 562000.0, "num": 1800, "resolution": 10.0 },
              "y": { "start": 4172000.0, "stop": 4184000.0, "num": 1200, "resolution": 10.0 }
            }
          },
          "domainset": {
            "generalGrid": {
              "srsName": "http://www.opengis.net/def/crs/EPSG/0/32610",
              "axisLabels": ["x", "y"],
              "axis": [
                { "lowerBound": 544000.0, "upperBound": 562000.0, "resolution": 10.0 },
                { "lowerBound": 4172000.0, "upperBound": 4184000.0, "resolution": 10.0 }
              ]
            }
          },
          "rangetype": {
            "field": [
              { "name": "band_1", "definition": "FLOAT32" }
            ]
          },
          "defaultFields": ["band_1"]
        }
        """;

    internal const string SampleSchemaJson = """
        {
          "$schema": "https://json-schema.org/draft/2020-12/schema",
          "type": "object",
          "title": "Digital Elevation Model",
          "description": "Selectable bands",
          "properties": {
            "band_1": {
              "type": "number",
              "title": "Elevation",
              "description": "Meters above sea level",
              "minimum": -10.0,
              "maximum": 3500.0,
              "x-ogc-propertySeq": 1,
              "x-ogc-variableType": "continuous",
              "x-honua-pixelType": "32BF",
              "x-honua-noDataValue": -9999.0
            }
          }
        }
        """;

    [Fact]
    public async Task GetLandingPageAsync_ParsesLandingPageAndLinks()
    {
        const string json = """
            {
              "title": "Honua OGC API Coverages",
              "description": "Coverage access",
              "links": [
                { "href": "https://honua.test/ogc/coverages/collections", "rel": "data", "type": "application/json", "title": "Collections" }
              ]
            }
            """;

        var (client, handler) = CreateClient(_ => RecordingHttpMessageHandler.JsonResponse(json));
        var landing = await client.GetLandingPageAsync();

        Assert.Equal("Honua OGC API Coverages", landing.Title);
        Assert.Equal("Coverage access", landing.Description);
        Assert.Single(landing.Links);
        Assert.Equal("data", landing.Links[0].Rel);
        Assert.Equal("/ogc/coverages?f=json", handler.Requests[0].RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task GetConformanceAsync_ParsesConformanceClasses()
    {
        const string json = """
            {
              "conformsTo": [
                "http://www.opengis.net/spec/ogcapi-coverages-1/1.0/conf/core",
                "http://www.opengis.net/spec/ogcapi-coverages-1/1.0/conf/geotiff"
              ],
              "links": []
            }
            """;

        var (client, handler) = CreateClient(
            _ => RecordingHttpMessageHandler.JsonResponse(json),
            apiPath: "custom/coverages/");

        var conformance = await client.GetConformanceAsync();

        Assert.Equal(2, conformance.ConformsTo.Count);
        Assert.Equal("/custom/coverages/conformance?f=json", handler.Requests[0].RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task ListCollectionsAndGetCollectionAndSchema_ParsePayloads()
    {
        var (client, handler) = CreateClient(req =>
        {
            var path = req.RequestUri!.AbsolutePath;
            if (path.EndsWith("/collections", StringComparison.Ordinal))
            {
                return RecordingHttpMessageHandler.JsonResponse($"{{\"collections\":[{SampleCollectionJson}],\"links\":[]}}");
            }

            if (path.EndsWith("/schema", StringComparison.Ordinal))
            {
                return RecordingHttpMessageHandler.JsonResponse(SampleSchemaJson);
            }

            return RecordingHttpMessageHandler.JsonResponse(SampleCollectionJson);
        });

        var collections = await client.ListCollectionsAsync();
        var collection = await client.GetCollectionAsync("dem-1");
        var schema = await client.GetSchemaAsync("dem-1");

        Assert.Single(collections);
        Assert.Equal("dem-1", collection.Id);
        Assert.Equal(1800, collection.Grid!.Width);
        Assert.Equal(1200, collection.Grid.Height);
        Assert.Equal("band_1", collection.RangeType!.Fields![0].Name);
        Assert.Equal(-9999.0, schema.Properties["band_1"].NoDataValue);
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task GetCoverageAsync_StreamsGeoTiffAndParsesHeadersAndQueryParameters()
    {
        var tiffBytes = RecordingHttpMessageHandler.MinimalGeoTiffBytes();
        var (client, handler) = CreateClient(_ =>
        {
            var response = RecordingHttpMessageHandler.BinaryResponse(tiffBytes, "image/tiff");
            response.Headers.TryAddWithoutValidation("Content-Bbox", "-122.5,37.7,-122.3,37.8");
            response.Headers.TryAddWithoutValidation("Content-Crs", "<http://www.opengis.net/def/crs/EPSG/0/3857>");
            response.Headers.TryAddWithoutValidation("Link", "<https://honua.test/ogc/coverages/collections/dem-1/coverage?f=png>; rel=\"alternate\"");
            return response;
        });

        var request = BuildFullCoverageRequest();
        await using var result = await client.GetCoverageAsync("dem-1", request);
        using var ms = new MemoryStream();
        await result.Content.CopyToAsync(ms);

        Assert.Equal(tiffBytes, ms.ToArray());
        Assert.Equal("image/tiff", result.ContentType);
        Assert.Equal(tiffBytes.Length, result.ContentLength);
        Assert.Equal([-122.5, 37.7, -122.3, 37.8], result.ContentBbox);
        Assert.Equal("<http://www.opengis.net/def/crs/EPSG/0/3857>", result.ContentCrs);
        Assert.Contains("rel=\"alternate\"", result.LinkHeader, StringComparison.Ordinal);
        AssertFullCoverageQuery(handler.Requests[0].RequestUri!.Query);
    }

    private static OgcCoverageRequest BuildFullCoverageRequest() => new()
    {
        Format = OgcCoverageFormat.GeoTiff,
        Bbox = [-122.5, 37.7, -122.3, 37.8],
        BboxCrs = "http://www.opengis.net/def/crs/OGC/1.3/CRS84",
        Crs = "http://www.opengis.net/def/crs/EPSG/0/3857",
        Properties = ["band_1", "band_2"],
        Resolution = [10, 10],
        ScaleFactor = 2.0,
        ScaleWidth = 512,
        ScaleHeight = 256,
        ScaleAxes = "x(2),y(2)",
        DateTime = "2026-01-01T00:00:00Z",
        Subsets = ["Lon(-122.5:-122.3)", "Lat(37.7:37.8)"],
        Token = "tok-123",
        AdditionalParameters = new Dictionary<string, string?> { ["custom"] = "val" },
    };

    private static void AssertFullCoverageQuery(string query)
    {
        foreach (var fragment in new[]
        {
            "f=geotiff",
            "bbox=-122.5%2C37.7%2C-122.3%2C37.8",
            "bbox-crs=",
            "crs=",
            "properties=band_1%2Cband_2",
            "resolution=10%2C10",
            "scale-factor=2",
            "scale-size=512%2C256",
            "scale-axes=",
            "datetime=",
            "subset=Lon",
            "subset=Lat",
            "token=tok-123",
            "custom=val",
        })
        {
            Assert.Contains(fragment, query, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task GetCoverageAsync_SupportsFormatOverrideAndExplicitScaleSizeAndPng()
    {
        var (client, handler) = CreateClient(_ => RecordingHttpMessageHandler.BinaryResponse([1, 2, 3], "image/png"));

        using var png = await client.GetCoverageAsync("dem-1", new OgcCoverageRequest
        {
            Format = OgcCoverageFormat.Png,
            ScaleSize = "x(256),y(128)",
        });
        using var overrideResp = await client.GetCoverageAsync("dem-1", new OgcCoverageRequest
        {
            Format = OgcCoverageFormat.Png,
            FormatOverride = "image/tiff",
        });

        Assert.Contains("f=png", handler.Requests[0].RequestUri!.Query, StringComparison.Ordinal);
        Assert.Contains("scale-size=x%28256%29%2Cy%28128%29", handler.Requests[0].RequestUri!.Query, StringComparison.Ordinal);
        Assert.Contains("f=image%2Ftiff", handler.Requests[1].RequestUri!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetCoverageAsync_Http413_ThrowsHonuaRasterBudgetExceptionWithPayloadDetails()
    {
        const string payload = """
            {
              "type": "https://honua.io/problems/raster-budget-exceeded",
              "title": "Coverage request exceeds synchronous budget",
              "status": 413,
              "detail": "Requested 16384x16384 pixels exceeds synchronous cap; promote to async job.",
              "maxPixels": 67108864
            }
            """;

        var (client, _) = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.RequestEntityTooLarge)
        {
            Content = new StringContent(payload, Encoding.UTF8, "application/problem+json"),
        });

        var ex = await Assert.ThrowsAsync<HonuaRasterBudgetException>(() => client.GetCoverageAsync("dem-1"));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, ex.StatusCode);
        Assert.Equal(413, ex.HttpStatus);
        Assert.Contains("exceeds synchronous cap", ex.Message, StringComparison.Ordinal);
        Assert.Equal("https://honua.io/problems/raster-budget-exceeded", ex.ProblemDetails?.Type);
        Assert.Equal("Coverage request exceeds synchronous budget", ex.ProblemDetails?.Title);
        Assert.True(ex.Details.HasValue);
        Assert.Equal(67108864, ex.Details!.Value.GetProperty("maxPixels").GetInt64());
        Assert.Equal(413, ex.ProblemDetails!.Status);
    }

    [Fact]
    public async Task ErrorHandling_MapsProblemDetailsAndInvalidJsonToHonuaHttpException()
    {
        var (notFoundClient, _) = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent(
                """{"type":"about:blank","title":"Not Found","status":404,"detail":"Coverage 'missing' was not found."}""",
                Encoding.UTF8,
                "application/problem+json"),
        });

        var notFound = await Assert.ThrowsAsync<HonuaHttpException>(() => notFoundClient.GetCollectionAsync("missing"));
        Assert.Equal(HttpStatusCode.NotFound, notFound.StatusCode);
        Assert.Equal(404, notFound.HttpStatus);
        Assert.Equal("Coverage 'missing' was not found.", notFound.Message);

        var (badJsonClient, _) = CreateClient(_ => RecordingHttpMessageHandler.JsonResponse("{not-json"));
        await Assert.ThrowsAsync<HonuaHttpException>(() => badJsonClient.GetLandingPageAsync());

        var (nullJsonClient, _) = CreateClient(_ => RecordingHttpMessageHandler.JsonResponse("null"));
        await Assert.ThrowsAsync<HonuaHttpException>(() => nullJsonClient.GetLandingPageAsync());
    }

    [Fact]
    public async Task RequestValidation_RejectsInvalidParameters()
    {
        var (client, _) = CreateClient(_ => RecordingHttpMessageHandler.BinaryResponse([1], "image/tiff"));

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetCollectionAsync(" "));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetCoverageAsync("dem-1", new OgcCoverageRequest { Bbox = [1, 2, 3] }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetCoverageAsync("dem-1", new OgcCoverageRequest { Bbox = [0, double.NaN, 1, 1] }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetCoverageAsync("dem-1", new OgcCoverageRequest { Bbox = [0, 10, 1, 5] }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetCoverageAsync("dem-1", new OgcCoverageRequest { Bbox = [0, 0, 10, 1, 1, 5] }));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetCoverageAsync("dem-1", new OgcCoverageRequest { Resolution = [1, 2, 3] }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetCoverageAsync("dem-1", new OgcCoverageRequest { Resolution = [0] }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetCoverageAsync("dem-1", new OgcCoverageRequest { ScaleFactor = -1 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetCoverageAsync("dem-1", new OgcCoverageRequest { ScaleWidth = 100 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetCoverageAsync("dem-1", new OgcCoverageRequest { ScaleWidth = 0, ScaleHeight = 100 }));
    }

    internal static (HonuaOgcCoveragesClient Client, RecordingHttpMessageHandler Handler) CreateClient(
        Func<HttpRequestMessage, HttpResponseMessage> responder,
        string apiPath = "/ogc/coverages")
    {
        var handler = new RecordingHttpMessageHandler(responder);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var options = new HonuaCoveragesClientOptions
        {
            BaseAddress = new Uri("https://honua.test"),
            CoveragesApiPath = apiPath,
        };
        return (new HonuaOgcCoveragesClient(httpClient, options), handler);
    }
}
