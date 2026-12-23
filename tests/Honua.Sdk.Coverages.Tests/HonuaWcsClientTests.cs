// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Net;
using System.Text;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Coverages.Exceptions;
using Honua.Sdk.Coverages.Wcs;
using Honua.Sdk.Coverages.Wcs.Models;
using Xunit;

namespace Honua.Sdk.Coverages.Tests;

public sealed class HonuaWcsClientTests
{
    private const string SampleCapabilitiesXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <wcs:Capabilities version="2.0.1"
            xmlns:wcs="http://www.opengis.net/wcs/2.0"
            xmlns:ows="http://www.opengis.net/ows/2.0"
            xmlns:crs="http://www.opengis.net/wcs/crs/1.0">
          <ows:ServiceIdentification>
            <ows:Title>Honua WCS 2.0.1</ows:Title>
            <ows:Abstract>Honua Web Coverage Service</ows:Abstract>
          </ows:ServiceIdentification>
          <ows:ServiceProvider>
            <ows:ProviderName>Honua</ows:ProviderName>
          </ows:ServiceProvider>
          <ows:OperationsMetadata>
            <ows:Operation name="GetCapabilities" />
            <ows:Operation name="DescribeCoverage" />
            <ows:Operation name="GetCoverage" />
          </ows:OperationsMetadata>
          <wcs:ServiceMetadata>
            <wcs:formatSupported>image/tiff</wcs:formatSupported>
            <wcs:formatSupported>image/png</wcs:formatSupported>
            <wcs:formatSupported>image/jpeg</wcs:formatSupported>
            <wcs:Extension>
              <crs:crsSupported>http://www.opengis.net/def/crs/EPSG/0/4326</crs:crsSupported>
              <crs:crsSupported>http://www.opengis.net/def/crs/EPSG/0/3857</crs:crsSupported>
            </wcs:Extension>
          </wcs:ServiceMetadata>
          <wcs:Contents>
            <wcs:CoverageSummary>
              <ows:Title>Elevation</ows:Title>
              <ows:Abstract>DEM layer</ows:Abstract>
              <ows:WGS84BoundingBox>
                <ows:LowerCorner>-122.5 37.7</ows:LowerCorner>
                <ows:UpperCorner>-122.3 37.8</ows:UpperCorner>
              </ows:WGS84BoundingBox>
              <wcs:CoverageId>coverage_1</wcs:CoverageId>
              <wcs:CoverageSubtype>RectifiedGridCoverage</wcs:CoverageSubtype>
            </wcs:CoverageSummary>
          </wcs:Contents>
        </wcs:Capabilities>
        """;

    private const string SampleDescribeXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <wcs:CoverageDescriptions
            xmlns:wcs="http://www.opengis.net/wcs/2.0"
            xmlns:gml="http://www.opengis.net/gml/3.2"
            xmlns:gmlcov="http://www.opengis.net/gmlcov/1.0"
            xmlns:swe="http://www.opengis.net/swe/2.0">
          <wcs:CoverageDescription gml:id="coverage_1">
            <gml:boundedBy>
              <gml:Envelope srsName="http://www.opengis.net/def/crs/OGC/1.3/CRS84" srsDimension="2" axisLabels="x y">
                <gml:lowerCorner>-122.5 37.7</gml:lowerCorner>
                <gml:upperCorner>-122.3 37.8</gml:upperCorner>
              </gml:Envelope>
            </gml:boundedBy>
            <wcs:CoverageId>coverage_1</wcs:CoverageId>
            <gml:domainSet>
              <gml:RectifiedGrid gml:id="grid_coverage_1" dimension="2">
                <gml:limits>
                  <gml:GridEnvelope>
                    <gml:low>0 0</gml:low>
                    <gml:high>511 255</gml:high>
                  </gml:GridEnvelope>
                </gml:limits>
                <gml:axisLabels>x y</gml:axisLabels>
                <gml:origin>
                  <gml:Point gml:id="origin_coverage_1">
                    <gml:pos>-122.5 37.8</gml:pos>
                  </gml:Point>
                </gml:origin>
                <gml:offsetVector>0.000390625 0</gml:offsetVector>
                <gml:offsetVector>0 -0.000390625</gml:offsetVector>
              </gml:RectifiedGrid>
            </gml:domainSet>
            <gmlcov:rangeType>
              <swe:DataRecord>
                <swe:field name="band1">
                  <swe:Quantity definition="http://www.opengis.net/def/property/OGC/0/coverage-value">
                    <swe:label>Band 1</swe:label>
                    <swe:description>Pixel type: 32BF</swe:description>
                    <swe:nilValues>
                      <swe:NilValues>
                        <swe:nilValue reason="http://www.opengis.net/def/nil/OGC/0/NoData">-9999</swe:nilValue>
                      </swe:NilValues>
                    </swe:nilValues>
                    <swe:uom code="unity" />
                  </swe:Quantity>
                </swe:field>
              </swe:DataRecord>
            </gmlcov:rangeType>
            <wcs:ServiceParameters>
              <wcs:CoverageSubtype>RectifiedGridCoverage</wcs:CoverageSubtype>
              <wcs:nativeFormat>image/tiff</wcs:nativeFormat>
            </wcs:ServiceParameters>
          </wcs:CoverageDescription>
        </wcs:CoverageDescriptions>
        """;

    private const string SampleOwsExceptionXml = """
        <?xml version="1.0" encoding="utf-8"?>
        <ows:ExceptionReport version="2.0.0" xmlns:ows="http://www.opengis.net/ows/2.0">
          <ows:Exception exceptionCode="NoSuchCoverage" locator="COVERAGEID">
            <ows:ExceptionText>Coverage 'missing' was not found.</ows:ExceptionText>
          </ows:Exception>
        </ows:ExceptionReport>
        """;

    [Fact]
    public async Task GetCapabilitiesAsync_ParsesCapabilitiesAndFormatsQuery()
    {
        var (client, handler) = CreateClient(_ => RecordingHttpMessageHandler.XmlResponse(SampleCapabilitiesXml));

        var caps = await client.GetCapabilitiesAsync(
            request: new WcsCapabilitiesRequest
            {
                AcceptVersions = ["2.0.1"],
                AcceptFormats = ["application/xml"],
                Sections = ["ServiceIdentification", "Contents"],
            });

        Assert.Equal("2.0.1", caps.Version);
        Assert.Equal("Honua WCS 2.0.1", caps.Title);
        Assert.Equal("Honua", caps.ProviderName);
        Assert.Equal(3, caps.FormatsSupported.Count);
        Assert.Equal(2, caps.SupportedCrs.Count);
        Assert.Equal(["GetCapabilities", "DescribeCoverage", "GetCoverage"], caps.Operations);
        Assert.Single(caps.Coverages);
        Assert.Equal("coverage_1", caps.Coverages[0].CoverageId);
        Assert.Equal(-122.5, caps.Coverages[0].Wgs84BoundingBox!.MinX);

        var uri = handler.Requests[0].RequestUri!;
        Assert.Equal("/ogc/wcs/elevation", uri.AbsolutePath);
        Assert.Contains("SERVICE=WCS", uri.Query, StringComparison.Ordinal);
        Assert.Contains("REQUEST=GetCapabilities", uri.Query, StringComparison.Ordinal);
        Assert.Contains("ACCEPTVERSIONS=2.0.1", uri.Query, StringComparison.Ordinal);
        Assert.Contains("SECTIONS=ServiceIdentification%2CContents", uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task EndpointPathTemplates_SupportHonuaAliasesAndFixedPath()
    {
        var (aliasClient, aliasHandler) = CreateClient(
            _ => RecordingHttpMessageHandler.XmlResponse(SampleCapabilitiesXml),
            template: "/rest/services/{serviceId}/ImageServer/WCS");
        await aliasClient.GetCapabilitiesAsync(serviceId: "dem-svc");
        Assert.Equal("/rest/services/dem-svc/ImageServer/WCS", aliasHandler.Requests[0].RequestUri!.AbsolutePath);

        var (fixedClient, fixedHandler) = CreateClient(
            _ => RecordingHttpMessageHandler.XmlResponse(SampleCapabilitiesXml),
            template: "ogc/services/fixed/wcs",
            defaultServiceId: null);
        await fixedClient.GetCapabilitiesAsync();
        Assert.Equal("/ogc/services/fixed/wcs", fixedHandler.Requests[0].RequestUri!.AbsolutePath);

        var (missingClient, _) = CreateClient(
            _ => RecordingHttpMessageHandler.XmlResponse(SampleCapabilitiesXml),
            defaultServiceId: null);
        await Assert.ThrowsAsync<ArgumentException>(() => missingClient.GetCapabilitiesAsync());
    }

    [Fact]
    public async Task DescribeCoverageAsync_ParsesGridAndRangeFields()
    {
        var (client, handler) = CreateClient(_ => RecordingHttpMessageHandler.XmlResponse(SampleDescribeXml));

        var desc = await client.DescribeCoverageAsync("coverage_1");

        Assert.Equal("coverage_1", desc.CoverageId);
        Assert.Equal("RectifiedGridCoverage", desc.CoverageSubtype);
        Assert.Equal("image/tiff", desc.NativeFormat);
        Assert.Equal(512, desc.Width);
        Assert.Equal(256, desc.Height);
        Assert.Equal(["x", "y"], desc.AxisLabels);
        Assert.Equal([-122.5, 37.8], desc.GridOrigin);
        Assert.Equal(2, desc.OffsetVectors.Count);
        Assert.Single(desc.RangeFields);
        Assert.Equal("band1", desc.RangeFields[0].Name);
        Assert.Equal(-9999.0, desc.RangeFields[0].NoDataValue);
        Assert.Equal("unity", desc.RangeFields[0].UnitOfMeasure);
        Assert.Contains("COVERAGEID=coverage_1", handler.Requests[0].RequestUri!.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetCoverageAsync_StreamsGeoTiffAndSendsAllKvpParameters()
    {
        var tiffBytes = RecordingHttpMessageHandler.MinimalGeoTiffBytes();
        var (client, handler) = CreateClient(_ => RecordingHttpMessageHandler.BinaryResponse(tiffBytes, "image/tiff"));

        await using var result = await client.GetCoverageAsync(new WcsGetCoverageRequest
        {
            ServiceId = "terrain",
            CoverageId = "coverage_1",
            Format = "image/tiff",
            Subsets = ["x(-122.5,-122.3)", "y(37.7,37.8)"],
            SubsettingCrs = "http://www.opengis.net/def/crs/OGC/1.3/CRS84",
            OutputCrs = "http://www.opengis.net/def/crs/EPSG/0/3857",
            Bbox = [-122.5, 37.7, -122.3, 37.8],
            BboxCrs = "EPSG:4326",
            RangeSubset = ["band1"],
            ScaleWidth = 256,
            ScaleHeight = 128,
            ScaleFactor = 2,
            ScaleAxes = "x(2),y(2)",
            ScaleExtent = "x(0:255),y(0:127)",
            Interpolation = "http://www.opengis.net/def/interpolation/OGC/1/linear",
            DateTime = "2026-01-01T00:00:00Z",
            Time = "2026-01-01",
            Token = "tok",
            AdditionalParameters = new Dictionary<string, string?> { ["extra"] = "1" },
        });

        using var ms = new MemoryStream();
        await result.Content.CopyToAsync(ms);

        Assert.Equal(tiffBytes, ms.ToArray());
        Assert.Equal("image/tiff", result.ContentType);
        var uri = handler.Requests[0].RequestUri!;
        Assert.Equal("/ogc/wcs/terrain", uri.AbsolutePath);
        Assert.Contains("REQUEST=GetCoverage", uri.Query, StringComparison.Ordinal);
        Assert.Contains("COVERAGEID=coverage_1", uri.Query, StringComparison.Ordinal);
        Assert.Contains("SCALESIZE=x%28256%29%2Cy%28128%29", uri.Query, StringComparison.Ordinal);
        Assert.Contains("SCALEFACTOR=2", uri.Query, StringComparison.Ordinal);
        Assert.Contains("RANGESUBSET=band1", uri.Query, StringComparison.Ordinal);
        Assert.Contains("INTERPOLATION=", uri.Query, StringComparison.Ordinal);
        Assert.Contains("extra=1", uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ErrorHandling_ParsesOwsExceptionReportsServiceExceptionsAnd413Budget()
    {
        var (owsClient, _) = CreateClient(_ => RecordingHttpMessageHandler.XmlResponse(SampleOwsExceptionXml, HttpStatusCode.NotFound));
        var owsEx = await Assert.ThrowsAsync<HonuaOwsException>(() => owsClient.DescribeCoverageAsync("missing"));
        Assert.Equal(HttpStatusCode.NotFound, owsEx.StatusCode);
        Assert.Equal("NoSuchCoverage", owsEx.ExceptionCode);
        Assert.Equal("COVERAGEID", owsEx.Locator);
        Assert.Contains("missing", owsEx.Message, StringComparison.Ordinal);

        // OWS ExceptionReport returned with HTTP 200 on GetCoverage must also throw HonuaOwsException
        var (okExceptionClient, _) = CreateClient(_ => RecordingHttpMessageHandler.XmlResponse(SampleOwsExceptionXml, HttpStatusCode.OK));
        var okEx = await Assert.ThrowsAsync<HonuaOwsException>(() =>
            okExceptionClient.GetCoverageAsync(new WcsGetCoverageRequest { CoverageId = "missing" }));
        Assert.Equal("NoSuchCoverage", okEx.ExceptionCode);

        // WCS 1.0 ServiceExceptionReport
        const string seXml = """<ServiceExceptionReport><ServiceException code="InvalidFormat" locator="FORMAT">Bad format</ServiceException></ServiceExceptionReport>""";
        var (seClient, _) = CreateClient(_ => RecordingHttpMessageHandler.XmlResponse(seXml, HttpStatusCode.BadRequest));
        var seEx = await Assert.ThrowsAsync<HonuaOwsException>(() => seClient.GetCapabilitiesAsync());
        Assert.Equal("InvalidFormat", seEx.ExceptionCode);
        Assert.Equal("Bad format", seEx.Message);

        // HTTP 413 -> HonuaRasterBudgetException
        var (budgetClient, _) = CreateClient(_ => new HttpResponseMessage(HttpStatusCode.RequestEntityTooLarge)
        {
            Content = new StringContent("""{"title":"Budget Exceeded","detail":"Output exceeds synchronous limit."}""", Encoding.UTF8, "application/problem+json"),
        });
        var budgetEx = await Assert.ThrowsAsync<HonuaRasterBudgetException>(() =>
            budgetClient.GetCoverageAsync(new WcsGetCoverageRequest { CoverageId = "coverage_1" }));
        Assert.Equal(413, budgetEx.HttpStatus);
        Assert.Equal("Output exceeds synchronous limit.", budgetEx.Message);
    }

    [Fact]
    public async Task UnexpectedXmlAndInvalidXmlAndValidation_ThrowExpectedExceptions()
    {
        var (unexpectedXmlClient, _) = CreateClient(_ => RecordingHttpMessageHandler.XmlResponse("<unexpected />", HttpStatusCode.OK));
        await Assert.ThrowsAsync<HonuaOwsException>(() =>
            unexpectedXmlClient.GetCoverageAsync(new WcsGetCoverageRequest { CoverageId = "c1" }));

        var (badXmlClient, _) = CreateClient(_ => RecordingHttpMessageHandler.XmlResponse("<broken", HttpStatusCode.OK));
        await Assert.ThrowsAsync<HonuaOwsException>(() => badXmlClient.GetCapabilitiesAsync());

        var (emptyDescClient, _) = CreateClient(_ => RecordingHttpMessageHandler.XmlResponse("<wcs:CoverageDescriptions xmlns:wcs='http://www.opengis.net/wcs/2.0' />"));
        await Assert.ThrowsAsync<HonuaOwsException>(() => emptyDescClient.DescribeCoverageAsync("c1"));

        var (client, _) = CreateClient(_ => RecordingHttpMessageHandler.BinaryResponse([1], "image/tiff"));
        await Assert.ThrowsAsync<ArgumentException>(() => client.DescribeCoverageAsync(" "));
        await Assert.ThrowsAsync<ArgumentException>(() => client.DescribeCoverageAsync(Array.Empty<string>()));
        await Assert.ThrowsAsync<ArgumentException>(() => client.GetCoverageAsync(new WcsGetCoverageRequest { CoverageId = " " }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetCoverageAsync(new WcsGetCoverageRequest { CoverageId = "c1", ScaleWidth = 10 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.GetCoverageAsync(new WcsGetCoverageRequest { CoverageId = "c1", ScaleFactor = 0 }));
    }

    [Fact]
    public async Task RasterDataClient_GetsMetadataAndReadsWindowAndRejectsStatistics()
    {
        var tiffBytes = RecordingHttpMessageHandler.MinimalGeoTiffBytes();
        var (client, handler) = CreateClient(req =>
            req.RequestUri!.Query.Contains("REQUEST=DescribeCoverage", StringComparison.Ordinal)
                ? RecordingHttpMessageHandler.XmlResponse(SampleDescribeXml)
                : RecordingHttpMessageHandler.BinaryResponse(tiffBytes, "image/tiff"));

        IHonuaRasterDataClient raster = client;
        Assert.Equal("honua.wcs", raster.ProviderName);
        Assert.True(raster.RasterCapabilities.SupportsWindowReads);
        Assert.False(raster.RasterCapabilities.SupportsCoverageStatistics);

        var metadata = await raster.GetRasterMetadataAsync(new RasterMetadataRequest
        {
            Source = new SpatialDataSource { ServiceId = "elevation", DatasetId = "coverage_1" },
        });
        Assert.Equal("coverage_1", metadata.DatasetId);
        Assert.Equal(512, metadata.Width);
        Assert.Equal(256, metadata.Height);
        Assert.Equal(RasterPixelType.SinglePrecision, metadata.PixelType);
        Assert.Single(metadata.Bands);
        Assert.Equal(-9999.0, metadata.Bands[0].NoDataValue);

        await using var window = await raster.ReadWindowAsync(new RasterWindowReadRequest
        {
            Source = new SpatialDataSource { ServiceId = "elevation", DatasetId = "coverage_1" },
            Extent = new FeatureBoundingBox { MinX = -122.5, MinY = 37.7, MaxX = -122.3, MaxY = 37.8, Crs = "EPSG:4326" },
            Width = 128,
            Height = 64,
            Format = RasterWindowFormat.Png,
            BandIndexes = [1],
            ResamplingMethod = RasterResamplingMethod.Bilinear,
        });

        Assert.Contains("FORMAT=image%2Fpng", handler.Requests[^1].RequestUri!.Query, StringComparison.Ordinal);
        Assert.Contains("RANGESUBSET=band1", handler.Requests[^1].RequestUri!.Query, StringComparison.Ordinal);
        Assert.Contains("INTERPOLATION=http%3A%2F%2Fwww.opengis.net%2Fdef%2Finterpolation%2FOGC%2F1%2Flinear", handler.Requests[^1].RequestUri!.Query, StringComparison.Ordinal);

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            raster.GetCoverageStatisticsAsync(new RasterCoverageStatisticsRequest()));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            raster.GetRasterMetadataAsync(new RasterMetadataRequest { Source = new SpatialDataSource() }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            raster.ReadWindowAsync(new RasterWindowReadRequest
            {
                Source = new SpatialDataSource { DatasetId = "coverage_1" },
                Extent = new FeatureBoundingBox { MinX = 0, MinY = 0, MaxX = 1, MaxY = 1 },
                Width = -1,
                Height = 64,
            }));
    }

    private static (HonuaWcsClient Client, RecordingHttpMessageHandler Handler) CreateClient(
        Func<HttpRequestMessage, HttpResponseMessage> responder,
        string template = "/ogc/wcs/{serviceId}",
        string? defaultServiceId = "elevation")
    {
        var handler = new RecordingHttpMessageHandler(responder);
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var options = new HonuaWcsClientOptions
        {
            BaseAddress = new Uri("https://honua.test"),
            EndpointPathTemplate = template,
            DefaultServiceId = defaultServiceId,
        };
        return (new HonuaWcsClient(httpClient, options), handler);
    }
}
