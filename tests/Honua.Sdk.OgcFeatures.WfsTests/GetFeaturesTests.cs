// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Wfs.Exceptions;
using Honua.Sdk.OgcFeatures.Wfs.Formats;
using Honua.Sdk.OgcFeatures.Wfs.Models;
using Honua.Sdk.OgcFeatures.WfsTests.Fixtures;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class GetFeaturesTests
{
    private const string TwoFeatureResponse = """
        {
            "type": "FeatureCollection",
            "numberMatched": 42,
            "numberReturned": 2,
            "features": [
                {
                    "type": "Feature",
                    "id": "parcels.1",
                    "geometry": {
                        "type": "Point",
                        "coordinates": [-122.4194, 37.7749]
                    },
                    "properties": {
                        "parcel_id": "APN-001",
                        "area_sqm": 500.5,
                        "owner": "Alice"
                    }
                },
                {
                    "type": "Feature",
                    "id": "parcels.2",
                    "geometry": {
                        "type": "Polygon",
                        "coordinates": [[[-122.42, 37.77], [-122.41, 37.77], [-122.41, 37.78], [-122.42, 37.78], [-122.42, 37.77]]]
                    },
                    "properties": {
                        "parcel_id": "APN-002",
                        "area_sqm": 1200.0,
                        "owner": "Bob"
                    }
                }
            ]
        }
        """;

    [Theory]
    [InlineData("https://honua.test", "/wfs")]
    [InlineData("https://honua.test/gis", "/gis/wfs")]
    [InlineData("https://honua.test/gis/", "/gis/wfs")]
    [InlineData("https://honua.test//other.test/gis", "/other.test/gis/wfs")]
    public async Task EveryRequest_KeepsTheBasePathOfTheAddress(string address, string expectedPath)
    {
        var paths = new List<string>();
        using var handler = new MockHttpHandler(request =>
        {
            paths.Add(request.RequestUri!.AbsolutePath);
            throw new HttpRequestException("The recorder has no server.");
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri(address) };
        var client = new HonuaWfsClient(http);
        var delete = new FeatureEditRequest
        {
            Source = new FeatureSource { TypeName = "honua:parks" },
            DeleteIds = ["parks.1"],
        };

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetCapabilitiesAsync());
        await Assert.ThrowsAsync<HttpRequestException>(() => client.DescribeFeatureTypeAsync("honua:parks"));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "honua:parks" }));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetFeatureCountAsync("honua:parks"));
        await Assert.ThrowsAsync<HttpRequestException>(() => client.ApplyEditsAsync(delete));

        Assert.Equal(5, paths.Count);
        Assert.All(paths, path => Assert.Equal(expectedPath, path));
    }

    [Fact]
    public async Task GetFeatures_Success_ReturnsFeatureCollection()
    {
        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Contains("REQUEST=GetFeature", req.RequestUri!.Query);
            Assert.Contains("TYPENAMES=parcels", req.RequestUri.Query);
            Assert.Contains("OUTPUTFORMAT=application%2Fgeo%2Bjson", req.RequestUri.Query);
            return Task.FromResult(TestHelpers.CreateGeoJsonResponse(TwoFeatureResponse));
        });

        var result = await client.GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "parcels" });

        Assert.Equal(42, result.NumberMatched);
        Assert.Equal(2, result.NumberReturned);
        Assert.True(result.HasMoreResults);
        Assert.Equal(2, result.Features.Count);
    }

    [Fact]
    public async Task GetFeatures_MissingNumberReturned_FallsBackToFeatureCount()
    {
        const string response = """
            {
                "type": "FeatureCollection",
                "numberMatched": 42,
                "features": [
                    { "type": "Feature", "id": "parcels.1", "geometry": null, "properties": {} },
                    { "type": "Feature", "id": "parcels.2", "geometry": null, "properties": {} }
                ]
            }
            """;
        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateGeoJsonResponse(response)));

        var result = await client.GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "parcels" });

        Assert.Equal(2, result.NumberReturned);
        Assert.True(result.HasMoreResults);
        Assert.Equal(2, result.Features.Count);
    }

    [Fact]
    public async Task GetFeatures_ParsesFeatureProperties()
    {
        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateGeoJsonResponse(TwoFeatureResponse)));

        var result = await client.GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "parcels" });

        var f1 = result.Features[0];
        Assert.Equal("parcels.1", f1.Id);
        Assert.NotNull(f1.Geometry);
        Assert.Equal("Point", f1.Geometry.Type);
        Assert.Equal("APN-001", f1.Properties["parcel_id"].GetString());
        Assert.Equal(500.5, f1.Properties["area_sqm"].GetDouble());
    }

    [Fact]
    public async Task GetFeatures_ParsesGeometry()
    {
        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateGeoJsonResponse(TwoFeatureResponse)));

        var result = await client.GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "parcels" });

        var f2 = result.Features[1];
        Assert.Equal("Polygon", f2.Geometry!.Type);
        Assert.NotNull(f2.Geometry.Coordinates);
        Assert.Equal(JsonValueKind.Array, f2.Geometry.Coordinates.Value.ValueKind);
    }

    [Fact]
    public async Task GetFeatures_WithQueryParameters_BuildsCorrectUrl()
    {
        var client = TestHelpers.CreateClient(req =>
        {
            var query = req.RequestUri!.Query;
            Assert.Contains("COUNT=10", query);
            Assert.Contains("STARTINDEX=20", query);
            Assert.Contains("SORTBY=name%20ASC", query);
            Assert.Contains("SRSNAME=http%3A%2F%2Fwww.opengis.net%2Fdef%2Fcrs%2FEPSG%2F0%2F3857", query);
            Assert.Contains("PROPERTYNAME=name%2Cgeometry", query);
            return Task.FromResult(TestHelpers.CreateGeoJsonResponse(
                """{ "type": "FeatureCollection", "numberMatched": 0, "numberReturned": 0, "features": [] }"""));
        });

        await client.GetFeaturesAsync(new GetFeaturesRequest
        {
            TypeNames = "parcels",
            Count = 10,
            StartIndex = 20,
            SortBy = "name ASC",
            SrsName = "EPSG:3857",
            PropertyName = "name,geometry",
        });
    }

    [Fact]
    public async Task GetFeatures_SharedAbstraction_SerializesProviderNeutralParams()
    {
        string? capturedQuery = null;
        var client = TestHelpers.CreateClient(req =>
        {
            capturedQuery = req.RequestUri!.Query;
            return Task.FromResult(TestHelpers.CreateGeoJsonResponse(TwoFeatureResponse));
        });

        var result = await ((IHonuaFeatureQueryClient)client).QueryAsync(new FeatureQueryRequest
        {
            Source = new FeatureSource { TypeName = "parcels" },
            Filter = """<fes:Filter xmlns:fes="http://www.opengis.net/fes/2.0" />""",
            FilterLanguage = FeatureFilterLanguage.FesXml,
            FeatureIds = ["parcels.1"],
            Fields = ["parcel_id", "owner"],
            Limit = 10,
            Offset = 20,
            OrderBy = "owner ASC",
            Bbox = new FeatureBoundingBox { MinX = -122.5, MinY = 37.5, MaxX = -122.0, MaxY = 38.0, Crs = "EPSG:4326" },
            OutputCrs = "EPSG:3857",
        });

        Assert.NotNull(capturedQuery);
        Assert.Contains("TYPENAMES=parcels", capturedQuery);
        Assert.Contains("COUNT=10", capturedQuery);
        Assert.Contains("STARTINDEX=20", capturedQuery);
        Assert.Contains("SORTBY=owner%20ASC", capturedQuery);
        Assert.Contains("FILTER=", capturedQuery);
        Assert.Contains("RESOURCEID=parcels.1", capturedQuery);
        Assert.Contains("PROPERTYNAME=parcel_id%2Cowner", capturedQuery);
        Assert.Contains("SRSNAME=http%3A%2F%2Fwww.opengis.net%2Fdef%2Fcrs%2FEPSG%2F0%2F3857", capturedQuery);
        Assert.Contains("BBOX=", capturedQuery);
        Assert.Equal("wfs", result.ProviderName);
        Assert.Equal(2, result.Features.Count);
        Assert.Equal("parcels.1", result.Features[0].Id);
    }

    [Fact]
    public async Task GetFeatures_SharedAbstraction_UnsupportedQueryModeThrows()
    {
        var client = TestHelpers.CreateClient(_ => throw new InvalidOperationException("HTTP should not be called."));

        var ex = await Assert.ThrowsAsync<NotSupportedException>(
            () => ((IHonuaFeatureQueryClient)client).QueryAsync(new FeatureQueryRequest
            {
                Source = new FeatureSource { TypeName = "parcels" },
                ReturnIdsOnly = true,
            }));

        Assert.Contains("IDs-only", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetFeatures_SharedAbstraction_UnsupportedTimeAndStatisticsThrow()
    {
        var client = TestHelpers.CreateClient(_ => throw new InvalidOperationException("HTTP should not be called."));

        var ex = await Assert.ThrowsAsync<NotSupportedException>(
            () => ((IHonuaFeatureQueryClient)client).QueryAsync(new FeatureQueryRequest
            {
                Source = new FeatureSource { TypeName = "parcels" },
                TimeFilter = new FeatureTimeFilter
                {
                    Start = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero)
                },
                OutStatistics =
                [
                    new FeatureQueryStatistic
                    {
                        OnField = "parcel_id",
                        StatisticType = FeatureStatisticType.Count,
                        OutField = "COUNT_PARCELS"
                    }
                ],
            }));

        Assert.Contains("time filters", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("statistics", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetFeatures_SharedAbstraction_UnsupportedExplicitSpatialFilterThrows()
    {
        var client = TestHelpers.CreateClient(_ => throw new InvalidOperationException("HTTP should not be called."));

        var ex = await Assert.ThrowsAsync<NotSupportedException>(
            () => ((IHonuaFeatureQueryClient)client).QueryAsync(new FeatureQueryRequest
            {
                Source = new FeatureSource { TypeName = "parcels" },
                SpatialFilter = new FeatureSpatialFilter
                {
                    Geometry = JsonSerializer.SerializeToElement(new { x = -122.0, y = 38.0 }),
                    GeometryType = FeatureSpatialGeometryType.Point,
                    Crs = "EPSG:4326",
                    Relationship = FeatureSpatialRelationship.Intersects
                },
            }));

        Assert.Contains("spatial filters", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task HonuaSourceFacade_QueriesWfsClientAndAdvertisesEditCapabilities()
    {
        string? capturedQuery = null;
        var client = TestHelpers.CreateClient(req =>
        {
            capturedQuery = req.RequestUri!.Query;
            return Task.FromResult(TestHelpers.CreateGeoJsonResponse(
                TwoFeatureResponse.Replace("\"numberMatched\": 42", "\"numberMatched\": 2", StringComparison.Ordinal)));
        });
        var source = new HonuaSource(
            new SourceDescriptor
            {
                Id = "parcels",
                Protocol = FeatureProtocolIds.Wfs,
                Locator = new SourceLocator { TypeName = "parcels" }
            },
            client,
            client,
            client);

        var result = await source.QueryAsync(new SourceQuery { Where = "<fes:Filter />", FilterLanguage = FeatureFilterLanguage.FesXml });
        var ids = await source.QueryObjectIdsAsync();

        Assert.NotNull(capturedQuery);
        Assert.Contains("TYPENAMES=parcels", capturedQuery);
        Assert.Equal("wfs", result.ProviderName);
        Assert.Equal(["parcels.1", "parcels.2"], ids);
        Assert.Contains(FeatureCapabilities.ApplyEdits, source.Capabilities);
        Assert.Same(client, source.Protocol<HonuaWfsClient>());
    }

    [Fact]
    public async Task ApplyEditsAsync_SharedAbstraction_AdvertisesWfsTCapabilitiesAndExecutesTransaction()
    {
        const string txResponseXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <wfs:TransactionResponse xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:fes="http://www.opengis.net/fes/2.0" version="2.0.0">
              <wfs:TransactionSummary>
                <wfs:totalInserted>1</wfs:totalInserted>
              </wfs:TransactionSummary>
              <wfs:InsertResults>
                <wfs:Feature handle="add-0"><fes:ResourceId rid="parcels.42"/></wfs:Feature>
              </wfs:InsertResults>
            </wfs:TransactionResponse>
            """;
        var client = TestHelpers.CreateClient(_ => Task.FromResult(TestHelpers.CreateXmlResponse(txResponseXml)));
        var editClient = (IHonuaFeatureEditClient)client;

        using var nameDoc = System.Text.Json.JsonDocument.Parse("\"Oak\"");
        var response = await editClient.ApplyEditsAsync(new FeatureEditRequest
        {
            Source = new FeatureSource { TypeName = "parcels" },
            Adds =
            [
                new FeatureEditFeature
                {
                    Attributes = new Dictionary<string, System.Text.Json.JsonElement> { ["name"] = nameDoc.RootElement }
                }
            ]
        });

        Assert.Equal("wfs", editClient.ProviderName);
        Assert.True(editClient.EditCapabilities.SupportsAdds);
        Assert.True(editClient.EditCapabilities.SupportsUpdates);
        Assert.True(editClient.EditCapabilities.SupportsDeletes);
        Assert.True(editClient.EditCapabilities.SupportsRollbackOnFailure);
        Assert.Equal("WFS-T Transaction", editClient.EditCapabilities.NativeSurface);
        Assert.Null(editClient.EditCapabilities.UnsupportedReason);
        Assert.True(response.Succeeded);
        Assert.Equal("parcels.42", Assert.Single(response.AddResults).Id);
    }

    [Fact]
    public async Task GetFeatures_WithBbox_BuildsCorrectUrl()
    {
        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Contains("BBOX=", req.RequestUri!.Query);
            return Task.FromResult(TestHelpers.CreateGeoJsonResponse(
                """{ "type": "FeatureCollection", "numberMatched": 0, "numberReturned": 0, "features": [] }"""));
        });

        await client.GetFeaturesAsync(new GetFeaturesRequest
        {
            TypeNames = "parcels",
            Bbox = new WfsBoundingBox { MinX = -122.5, MinY = 37.5, MaxX = -122.0, MaxY = 38.0 },
        });
    }

    [Fact]
    public async Task GetFeatures_NullRequest_ThrowsArgumentNullException()
    {
        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateGeoJsonResponse("{}")));

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => client.GetFeaturesAsync((GetFeaturesRequest)null!));
    }

    [Fact]
    public async Task GetFeatures_XmlExceptionOnGeoJsonRequest_ThrowsHonuaOwsException()
    {
        var exceptionXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <ows:ExceptionReport xmlns:ows="http://www.opengis.net/ows/1.1" version="2.0.0">
              <ows:Exception exceptionCode="InvalidParameterValue" locator="TYPENAMES">
                <ows:ExceptionText>Type not found</ows:ExceptionText>
              </ows:Exception>
            </ows:ExceptionReport>
            """;

        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateXmlResponse(exceptionXml, HttpStatusCode.BadRequest)));

        var ex = await Assert.ThrowsAsync<HonuaOwsException>(
            () => client.GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "bad" }));

        Assert.Equal("InvalidParameterValue", ex.ExceptionCode);
    }

    [Fact]
    public async Task GetFeatures_HttpError_ThrowsHonuaOwsException()
    {
        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateErrorResponse(
                HttpStatusCode.ServiceUnavailable, "Service down", "text/plain")));

        var ex = await Assert.ThrowsAsync<HonuaOwsException>(
            () => client.GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "parcels" }));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, ex.StatusCode);
    }

    [Fact]
    public async Task GetFeatures_NumberMatchedUnknown_ReturnsNull()
    {
        var json = """
            {
                "type": "FeatureCollection",
                "numberMatched": "unknown",
                "numberReturned": 1,
                "features": [
                    { "type": "Feature", "id": "1", "geometry": null, "properties": {} }
                ]
            }
            """;

        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateGeoJsonResponse(json)));

        var result = await client.GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "parcels" });

        Assert.Null(result.NumberMatched);
        Assert.Equal(1, result.NumberReturned);
        Assert.True(result.HasMoreResults);
    }

    [Fact]
    public async Task GetFeatures_NumericId_ConvertedToString()
    {
        var json = """
            {
                "type": "FeatureCollection",
                "numberMatched": 1,
                "numberReturned": 1,
                "features": [
                    { "type": "Feature", "id": 42, "geometry": null, "properties": {} }
                ]
            }
            """;

        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateGeoJsonResponse(json)));

        var result = await client.GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "parcels" });

        Assert.Equal("42", result.Features[0].Id);
    }

    [Fact]
    public async Task GetFeatures_WithCustomHandler_UsesHandlerMediaType()
    {
        var handler = new RawStreamHandler("text/csv");

        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Contains("OUTPUTFORMAT=text%2Fcsv", req.RequestUri!.Query);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("id,name\n1,test", System.Text.Encoding.UTF8, "text/csv")
            });
        });

        var stream = await client.GetFeaturesAsync(
            new GetFeaturesRequest { TypeNames = "parcels" },
            handler);

        Assert.NotNull(stream);
    }

    [Fact]
    public async Task GetFeatures_WithGmlHandler_DoesNotStringifyXmlBody()
    {
        var gmlBody = """
            <wfs:FeatureCollection xmlns:wfs="http://www.opengis.net/wfs/2.0">
              <wfs:member><feature id="1"/></wfs:member>
            </wfs:FeatureCollection>
            """;

        var handler = new RawStreamHandler("application/gml+xml; version=3.2");

        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Contains("OUTPUTFORMAT=application%2Fgml%2Bxml", req.RequestUri!.Query);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(gmlBody, System.Text.Encoding.UTF8, "application/gml+xml")
            });
        });

        var stream = await client.GetFeaturesAsync(
            new GetFeaturesRequest { TypeNames = "parcels" },
            handler);

        Assert.NotNull(stream);
        using var reader = new System.IO.StreamReader(stream);
        var content = await reader.ReadToEndAsync();
        Assert.Contains("wfs:FeatureCollection", content);
    }

    [Fact]
    public async Task GetFeatures_WithGmlHandler_ErrorStillThrows()
    {
        var exceptionXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <ows:ExceptionReport xmlns:ows="http://www.opengis.net/ows/1.1" version="2.0.0">
              <ows:Exception exceptionCode="InvalidParameterValue" locator="TYPENAMES">
                <ows:ExceptionText>Type not found</ows:ExceptionText>
              </ows:Exception>
            </ows:ExceptionReport>
            """;

        var handler = new RawStreamHandler("application/gml+xml; version=3.2");

        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateXmlResponse(exceptionXml, HttpStatusCode.BadRequest)));

        var ex = await Assert.ThrowsAsync<HonuaOwsException>(
            () => client.GetFeaturesAsync(
                new GetFeaturesRequest { TypeNames = "bad" },
                handler));

        Assert.Equal("InvalidParameterValue", ex.ExceptionCode);
    }

    [Fact]
    public async Task GetFeatures_UnexpectedXmlOnSuccess_ThrowsContentTypeMismatch()
    {
        // Server returns 200 + XML that is NOT an ExceptionReport (e.g. GML fallback).
        // Client should throw a clear content-type mismatch rather than a confusing JsonException.
        var gmlBody = """
            <wfs:FeatureCollection xmlns:wfs="http://www.opengis.net/wfs/2.0">
              <wfs:member><feature id="1"/></wfs:member>
            </wfs:FeatureCollection>
            """;

        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(gmlBody, System.Text.Encoding.UTF8, "application/xml")
            }));

        var ex = await Assert.ThrowsAsync<HonuaOwsException>(
            () => client.GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "parcels" }));

        Assert.Equal(HonuaFailureKind.InvalidResponse, ex.FailureKind);
        Assert.Contains("application/geo+json", ex.Message);
        Assert.Contains("application/xml", ex.Message);
    }

    // ── OwnsResponseStream contract ───────────────────────────────────────

    [Fact]
    public void GeoJsonHandler_OwnsResponseStream_IsFalse()
    {
        IWfsOutputFormatHandler<WfsFeatureCollection> handler = new GeoJsonFeatureCollectionHandler();
        Assert.False(handler.OwnsResponseStream);
    }

    [Fact]
    public void RawStreamHandler_OwnsResponseStream_IsTrue()
    {
        IWfsOutputFormatHandler<Stream> handler = new RawStreamHandler();
        Assert.True(handler.OwnsResponseStream);
    }

    [Fact]
    public async Task GetFeatures_RawStreamHandler_StreamRemainsReadable()
    {
        var handler = new RawStreamHandler("text/csv");

        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("id,name\n1,test", System.Text.Encoding.UTF8, "text/csv")
            }));

        var stream = await client.GetFeaturesAsync(
            new GetFeaturesRequest { TypeNames = "parcels" },
            handler);

        using var reader = new System.IO.StreamReader(stream);
        var content = await reader.ReadToEndAsync();
        Assert.Contains("id,name", content);
    }

    // ── GetFeatureCountAsync ─────────────────────────────────────────────

    [Fact]
    public async Task GetFeatureCount_Success_ParsesXmlHitsResponse()
    {
        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Contains("RESULTTYPE=hits", req.RequestUri!.Query);
            Assert.Contains("TYPENAMES=parcels", req.RequestUri.Query);
            Assert.DoesNotContain("OUTPUTFORMAT", req.RequestUri.Query);
            return Task.FromResult(TestHelpers.CreateWfsHitsXmlResponse(150));
        });

        var count = await client.GetFeatureCountAsync("parcels");

        Assert.Equal(150L, count);
    }

    [Fact]
    public async Task GetFeatureCount_WithFilter_PassesFilter()
    {
        const string fesFilter =
            """<fes:Filter xmlns:fes="http://www.opengis.net/fes/2.0"><fes:PropertyIsEqualTo><fes:ValueReference>owner</fes:ValueReference><fes:Literal>Alice</fes:Literal></fes:PropertyIsEqualTo></fes:Filter>""";

        var client = TestHelpers.CreateClient(req =>
        {
            Assert.Contains("FILTER=", req.RequestUri!.Query);
            return Task.FromResult(TestHelpers.CreateWfsHitsXmlResponse(5));
        });

        var count = await client.GetFeatureCountAsync("parcels", fesFilter);

        Assert.Equal(5L, count);
    }

    [Fact]
    public async Task GetFeatureCount_NumberMatchedUnknown_ReturnsNull()
    {
        var xml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <wfs:FeatureCollection
              xmlns:wfs="http://www.opengis.net/wfs/2.0"
              timeStamp="2024-01-01T00:00:00Z"
              numberMatched="unknown"
              numberReturned="0" />
            """;

        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateXmlResponse(xml)));

        var count = await client.GetFeatureCountAsync("parcels");

        Assert.Null(count);
    }

    [Fact]
    public async Task GetFeatureCount_NullTypeName_ThrowsArgumentNullException()
    {
        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateGeoJsonResponse("{}")));

        await Assert.ThrowsAsync<ArgumentNullException>(
            () => client.GetFeatureCountAsync(null!));
    }

    // ── GeometryCollection ───────────────────────────────────────────────

    [Fact]
    public async Task GetFeatures_GeometryCollection_PreservesChildGeometries()
    {
        var json = """
            {
                "type": "FeatureCollection",
                "numberMatched": 1,
                "numberReturned": 1,
                "features": [
                    {
                        "type": "Feature",
                        "id": "gc.1",
                        "geometry": {
                            "type": "GeometryCollection",
                            "geometries": [
                                { "type": "Point", "coordinates": [100.0, 0.0] },
                                { "type": "LineString", "coordinates": [[101.0, 0.0], [102.0, 1.0]] }
                            ]
                        },
                        "properties": { "name": "multi" }
                    }
                ]
            }
            """;

        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateGeoJsonResponse(json)));

        var result = await client.GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "mixed" });

        var geometry = result.Features[0].Geometry;
        Assert.NotNull(geometry);
        Assert.Equal("GeometryCollection", geometry.Type);
        Assert.Null(geometry.Coordinates);
        Assert.NotNull(geometry.Geometries);
        Assert.Equal(2, geometry.Geometries.Count);
        Assert.Equal("Point", geometry.Geometries[0].Type);
        Assert.Equal("LineString", geometry.Geometries[1].Type);
        Assert.NotNull(geometry.Geometries[0].Coordinates);
    }

    [Fact]
    public async Task GetFeatureCount_ExceptionReport_ThrowsHonuaOwsException()
    {
        var exceptionXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <ows:ExceptionReport xmlns:ows="http://www.opengis.net/ows/1.1" version="2.0.0">
              <ows:Exception exceptionCode="InvalidParameterValue" locator="TYPENAMES">
                <ows:ExceptionText>Type not found</ows:ExceptionText>
              </ows:Exception>
            </ows:ExceptionReport>
            """;

        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateXmlResponse(exceptionXml, HttpStatusCode.BadRequest)));

        var ex = await Assert.ThrowsAsync<HonuaOwsException>(
            () => client.GetFeatureCountAsync("bad"));

        Assert.Equal("InvalidParameterValue", ex.ExceptionCode);
    }

    [Theory]
    [InlineData("""
        <?xml version="1.0" encoding="UTF-8"?>
        <ows:ExceptionReport xmlns:ows="http://www.opengis.net/ows/1.1" version="2.0.0">
          <ows:Exception exceptionCode="InvalidParameterValue" locator="TYPENAMES">
            <ows:ExceptionText>Unknown feature type</ows:ExceptionText>
          </ows:Exception>
        </ows:ExceptionReport>
        """)]
    [InlineData("""
        <ExceptionReport xmlns="http://www.opengis.net/ows/1.1" version="2.0.0">
          <Exception exceptionCode="InvalidParameterValue">
            <ExceptionText>Unknown feature type</ExceptionText>
          </Exception>
        </ExceptionReport>
        """)]
    public async Task GetFeatures_WithGmlHandler_Http200ExceptionReport_ThrowsHonuaOwsException(string exceptionXml)
    {
        var handler = new RawStreamHandler("application/gml+xml; version=3.2");
        var client = TestHelpers.CreateClient(_ =>
            Task.FromResult(TestHelpers.CreateXmlResponse(exceptionXml, HttpStatusCode.OK)));

        var ex = await Assert.ThrowsAsync<HonuaOwsException>(
            () => client.GetFeaturesAsync(new GetFeaturesRequest { TypeNames = "bad" }, handler));

        Assert.Equal(HttpStatusCode.OK, ex.StatusCode);
        Assert.Equal("InvalidParameterValue", ex.ExceptionCode);
        Assert.Contains("Unknown feature type", ex.Message, StringComparison.Ordinal);
    }
}
