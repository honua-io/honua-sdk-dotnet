// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.Wms;
using Honua.Sdk.OgcFeatures.Wms.Extensions;
using Honua.Sdk.OgcFeatures.Wmts;
using Honua.Sdk.OgcFeatures.Wmts.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.OgcFeatures.Tests;

public sealed class WmsAndWmtsClientTests
{
    private const string WmsCapabilitiesXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <WMS_Capabilities version="1.3.0" xmlns="http://www.opengis.net/wms">
          <Service><Title>Honua Parcels WMS</Title><Abstract>Parcel map service</Abstract></Service>
          <Capability>
            <Request>
              <GetMap><Format>image/png</Format><Format>image/jpeg</Format></GetMap>
              <GetFeatureInfo><Format>application/json</Format></GetFeatureInfo>
            </Request>
            <Layer queryable="1">
              <Name>parcels</Name><Title>Parcels</Title><CRS>EPSG:3857</CRS><CRS>EPSG:4326</CRS>
              <EX_GeographicBoundingBox>
                <westBoundLongitude>-122.5</westBoundLongitude><eastBoundLongitude>-122.3</eastBoundLongitude>
                <southBoundLatitude>37.7</southBoundLatitude><northBoundLatitude>37.8</northBoundLatitude>
              </EX_GeographicBoundingBox>
              <Style><Name>default</Name><Title>Default</Title></Style>
              <Layer>
                <Name>parcels_child</Name><Title>Child Parcels</Title><CRS>EPSG:32610</CRS>
              </Layer>
            </Layer>
          </Capability>
        </WMS_Capabilities>
        """;

    private const string WmtsCapabilitiesXml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Capabilities xmlns="http://www.opengis.net/wmts/1.0" xmlns:ows="http://www.opengis.net/ows/1.1" version="1.0.0">
          <ows:ServiceIdentification><ows:Title>Honua WMTS</ows:Title></ows:ServiceIdentification>
          <Contents>
            <Layer>
              <ows:Identifier>basemap</ows:Identifier><ows:Title>Basemap</ows:Title>
              <Style isDefault="true"><ows:Identifier>default</ows:Identifier></Style>
              <Format>image/png</Format>
              <TileMatrixSetLink><TileMatrixSet>GoogleMapsCompatible</TileMatrixSet></TileMatrixSetLink>
            </Layer>
            <TileMatrixSet>
              <ows:Identifier>GoogleMapsCompatible</ows:Identifier>
              <ows:SupportedCRS>urn:ogc:def:crs:EPSG::3857</ows:SupportedCRS>
              <TileMatrix>
                <ows:Identifier>0</ows:Identifier><ScaleDenominator>559082264.0287178</ScaleDenominator>
                <TopLeftCorner>-20037508.34278925 20037508.34278925</TopLeftCorner>
                <TileWidth>256</TileWidth><TileHeight>256</TileHeight><MatrixWidth>1</MatrixWidth><MatrixHeight>1</MatrixHeight>
              </TileMatrix>
            </TileMatrixSet>
          </Contents>
        </Capabilities>
        """;

    [Fact]
    public async Task Wms_GetCapabilitiesGetMapAndGetFeatureInfo_WorkEndToEnd()
    {
        var seenQueries = new List<string>();
        using var handler = CreateWmsHandler(seenQueries);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaWmsClient(http);

        var caps = await client.GetCapabilitiesAsync("parcels");
        Assert.Equal("1.3.0", caps.Version);
        Assert.Equal("Honua Parcels WMS", caps.Title);
        Assert.Equal(["image/png", "image/jpeg"], caps.GetMapFormats);
        Assert.True(caps.Layers[0].Queryable);
        Assert.Equal(-122.5, caps.Layers[0].GeographicBoundingBox!.WestBoundLongitude, 5);
        var child = Assert.Single(caps.Layers[0].Layers);
        Assert.True(child.Queryable);
        Assert.Contains("EPSG:4326", child.SupportedCrs);
        Assert.Contains("EPSG:32610", child.SupportedCrs);
        Assert.Single(child.Styles);
        Assert.Equal(-122.5, child.GeographicBoundingBox!.WestBoundLongitude, 5);

        var map = await client.GetMapAsync("parcels", new WmsGetMapRequest
        {
            Layers = ["parcels"],
            BoundingBox = "-13636000,4538000,-13614000,4552000",
            Width = 256,
            Height = 256,
        });
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], map.Data);

        var info = await client.GetFeatureInfoAsync("parcels", new WmsGetFeatureInfoRequest
        {
            Layers = ["parcels"],
            BoundingBox = "-13636000,4538000,-13614000,4552000",
            Column = 128,
            Row = 64,
        });
        Assert.Equal(7, info.Json!.Value.GetProperty("features")[0].GetProperty("id").GetInt32());
        Assert.Contains(
            seenQueries,
            q => q.StartsWith("/ogc/services/parcels/wms?", StringComparison.Ordinal)
                && q.Contains("I=128&J=64", StringComparison.Ordinal)
                && q.Contains("FORMAT=image%2Fpng", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Wms_GetFeatureInfo_SendsTheStylesTimeAndFilterOfTheMap()
    {
        var query = string.Empty;
        using var handler = new DelegateHandler(request =>
        {
            query = Uri.UnescapeDataString(request.RequestUri!.Query);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") });
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };

        await new HonuaWmsClient(http).GetFeatureInfoAsync("parcels", new WmsGetFeatureInfoRequest
        {
            Layers = ["parcels", "roads"],
            BoundingBox = "0,0,10,10",
            Column = 1,
            Row = 2,
            Styles = ["zoning", ""],
            Time = "2026-01-01",
            CqlFilter = "zone='R1'",
        });

        Assert.Contains("&STYLES=zoning,&", query, StringComparison.Ordinal);
        Assert.Contains("&TIME=2026-01-01", query, StringComparison.Ordinal);
        Assert.Contains("&CQL_FILTER=zone='R1'", query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wmts_GetTile_KeepsTheTextFormatThatWasRequested()
    {
        using var handler = new DelegateHandler(_ => Task.FromResult(
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}", Encoding.UTF8, "application/json") }));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };

        var tile = await new HonuaWmtsClient(http).GetTileAsync("basemap", new WmtsGetTileRequest
        {
            Layer = "parcels",
            TileMatrixSet = "WebMercatorQuad",
            TileMatrix = "0",
            TileRow = 0,
            TileCol = 0,
            Format = "application/json;type=utfgrid",
        });

        Assert.Equal("application/json", tile.ContentType);
    }

    [Theory]
    [InlineData("urn:ogc:def:crs:EPSG::4326", "90 -180")]
    [InlineData("urn:ogc:def:crs:OGC:1.3:CRS84", "-180 90")]
    public async Task Wmts_TopLeftCorner_HasTheLongitudeInX(string crs, string corner)
    {
        using var handler = new DelegateHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                $"""
                <Capabilities xmlns="http://www.opengis.net/wmts/1.0" xmlns:ows="http://www.opengis.net/ows/1.1" version="1.0.0"><Contents><TileMatrixSet>
                  <ows:Identifier>world</ows:Identifier><ows:SupportedCRS>{crs}</ows:SupportedCRS>
                  <TileMatrix><ows:Identifier>0</ows:Identifier><TopLeftCorner>{corner}</TopLeftCorner></TileMatrix>
                </TileMatrixSet></Contents></Capabilities>
                """,
                Encoding.UTF8,
                "application/xml"),
        }));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };

        var matrix = (await new HonuaWmtsClient(http).GetCapabilitiesAsync("basemap")).TileMatrixSets[0].TileMatrices[0];

        Assert.Equal((-180, 90), (matrix.TopLeftX, matrix.TopLeftY));
    }

    [Fact]
    public async Task Wms_GetMap_AcceptsSvgXmlImageResponse()
    {
        using var handler = new DelegateHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("<svg xmlns=\"http://www.w3.org/2000/svg\"/>", Encoding.UTF8, "image/svg+xml"),
        }));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaWmsClient(http);

        var svg = await client.GetMapAsync("parcels", new WmsGetMapRequest
        {
            Layers = ["parcels"],
            BoundingBox = "0,0,10,10",
            Format = "image/svg+xml",
        });
        Assert.Equal("image/svg+xml", svg.ContentType);
        Assert.Contains("<svg", Encoding.UTF8.GetString(svg.Data), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Wms_ParsesServiceExceptionReportEvenOnHttp200()
    {
        const string exceptionXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <ServiceExceptionReport xmlns="http://www.opengis.net/ogc" version="1.3.0">
              <ServiceException code="LayerNotDefined">Unknown layer 'missing'.</ServiceException>
            </ServiceExceptionReport>
            """;

        using var handler = new DelegateHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(exceptionXml, Encoding.UTF8, "text/xml"),
        }));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaWmsClient(http);

        var ex = await Assert.ThrowsAsync<HonuaOwsException>(() => client.GetMapAsync("parcels", new WmsGetMapRequest
        {
            Layers = ["missing"],
            BoundingBox = "0,0,10,10",
        }));
        Assert.Equal("LayerNotDefined", ex.ExceptionCode);
    }

    [Fact]
    public async Task Wmts_GetCapabilitiesAndGetTile_AndOwsException_WorkEndToEnd()
    {
        var seenQueries = new List<string>();
        using var handler = CreateWmtsHandler(seenQueries);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaWmtsClient(http);

        var caps = await client.GetCapabilitiesAsync("basemap");
        Assert.Equal("1.0.0", caps.Version);
        Assert.Equal("basemap", caps.Layers[0].Identifier);
        Assert.Equal(256, caps.TileMatrixSets[0].TileMatrices[0].TileWidth);

        var tile = await client.GetTileAsync("basemap", new WmtsGetTileRequest
        {
            Layer = "basemap",
            TileMatrixSet = "GoogleMapsCompatible",
            TileMatrix = "0",
            TileRow = 0,
            TileCol = 0,
        });
        Assert.Equal([1, 2, 3, 4], tile.Data);
        Assert.Contains(seenQueries, q => q.Contains("/ogc/services/basemap/wmts?", StringComparison.Ordinal));

        var ex = await Assert.ThrowsAsync<HonuaOwsException>(() => client.GetTileAsync("basemap", new WmtsGetTileRequest
        {
            Layer = "basemap",
            TileMatrixSet = "GoogleMapsCompatible",
            TileMatrix = "0",
            TileRow = 999,
            TileCol = 0,
        }));
        Assert.Equal("TileOutOfRange", ex.ExceptionCode);
        Assert.Equal("TILEROW", ex.Locator);
    }

    [Fact]
    public async Task Wms_RejectsDtdInCapabilitiesXml()
    {
        const string dtdXml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE WMS_Capabilities [<!ENTITY xxe "blocked">]>
            <WMS_Capabilities version="1.3.0"><Service><Title>&xxe;</Title></Service></WMS_Capabilities>
            """;

        using var handler = new DelegateHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(dtdXml, Encoding.UTF8, "text/xml"),
        }));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaWmsClient(http);

        await Assert.ThrowsAsync<HonuaOwsException>(() => client.GetCapabilitiesAsync("parcels"));
    }

    [Fact]
    public void DiRegistration_AddHonuaWmsAndAddHonuaWmts_ResolveClientsAndValidateOptions()
    {
        var services = new ServiceCollection();
        services.AddHonuaWms(o => o.BaseAddress = new Uri("https://honua.test"));
        services.AddHonuaWmts(o => o.BaseAddress = new Uri("https://honua.test"));

        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<IHonuaWmsClient>());
        Assert.NotNull(provider.GetRequiredService<IHonuaWmtsClient>());

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaWms(_ => { }));
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaWmts(_ => { }));
    }

    private static DelegateHandler CreateWmsHandler(List<string> seenQueries) => new(req =>
    {
        seenQueries.Add(req.RequestUri!.PathAndQuery);
        var q = req.RequestUri.Query;
        if (q.Contains("REQUEST=GetCapabilities", StringComparison.Ordinal))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(WmsCapabilitiesXml, Encoding.UTF8, "text/xml"),
            });
        }

        if (q.Contains("REQUEST=GetMap", StringComparison.Ordinal))
        {
            var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([0x89, 0x50, 0x4E, 0x47]) };
            resp.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            return Task.FromResult(resp);
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""{"type":"FeatureCollection","features":[{"id":7}]}""", Encoding.UTF8, "application/json"),
        });
    });

    private static DelegateHandler CreateWmtsHandler(List<string> seenQueries) => new(req =>
    {
        seenQueries.Add(req.RequestUri!.PathAndQuery);
        if (req.RequestUri.Query.Contains("REQUEST=GetCapabilities", StringComparison.Ordinal))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(WmtsCapabilitiesXml, Encoding.UTF8, "application/xml"),
            });
        }

        if (req.RequestUri.Query.Contains("TILEROW=999", StringComparison.Ordinal))
        {
            const string owsError = """
                <ows:ExceptionReport xmlns:ows="http://www.opengis.net/ows/1.1" version="1.1.0">
                  <ows:Exception exceptionCode="TileOutOfRange" locator="TILEROW">
                    <ows:ExceptionText>Row out of bounds.</ows:ExceptionText>
                  </ows:Exception>
                </ows:ExceptionReport>
                """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
            {
                Content = new StringContent(owsError, Encoding.UTF8, "application/xml"),
            });
        }

        var resp = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3, 4]) };
        resp.Content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return Task.FromResult(resp);
    });

    private sealed class DelegateHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request);
    }
}
