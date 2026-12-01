// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.GeoServices.MapServer;
using Honua.Sdk.OgcFeatures.Wms;
using Honua.Sdk.OgcFeatures.Wmts;

namespace Wave25GeospatialShowcase;

internal static class LegacyGisSection
{
    public static async Task<int> RunAsync(TextWriter output, CancellationToken cancellationToken)
    {
        var mapServerTileBytes = await RunMapServerAsync(output, cancellationToken);
        await RunWmsAsync(output, cancellationToken);
        var wmtsTileBytes = await RunWmtsAsync(output, cancellationToken);
        return mapServerTileBytes + wmtsTileBytes;
    }

    private static async Task<int> RunMapServerAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var http = InProcessMockHandler.CreateClient(RouteMapServerRequest);
        IHonuaMapServerClient client = new HonuaMapServerClient(http);

        var info = await client.GetServiceInfoAsync("parcels", cancellationToken);
        var exported = await client.ExportMapAsync(
            "parcels",
            new MapServerExportRequest { BoundingBox = "-122.5,37.7,-122.3,37.8", Width = 256, Height = 256 },
            cancellationToken);
        var identified = await client.IdentifyAsync(
            "parcels",
            new MapServerIdentifyRequest { Geometry = "-122.4,37.75", MapExtent = "-122.5,37.7,-122.3,37.8", ImageDisplay = "256,256,96" },
            cancellationToken);
        var found = await client.FindAsync(
            "parcels",
            new MapServerFindRequest { SearchText = "Harbor", LayerIds = [0], SearchFields = ["OWNER"] },
            cancellationToken);
        var legend = await client.GetLegendAsync("parcels", new MapServerLegendRequest { Size = 24 }, cancellationToken);
        var tile = await client.GetTileAsync("parcels", new MapServerTileRequest { Z = 2, Y = 1, X = 3 }, cancellationToken);

        await output.WriteLineAsync(
            $"[MapServer] map={info.MapName} exportBytes={exported.ImageBytes.Length} identify={identified.Results.Count} find={found.Results.Count} legendLayers={legend.Layers.Count} tileBytes={tile.Data.Length}",
            cancellationToken);

        return tile.Data.Length;
    }

    private static async Task RunWmsAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var http = InProcessMockHandler.CreateClient(RouteWmsRequest);
        IHonuaWmsClient client = new HonuaWmsClient(http);

        var caps = await client.GetCapabilitiesAsync("parcels", cancellationToken: cancellationToken);
        var image = await client.GetMapAsync(
            "parcels",
            new WmsGetMapRequest { Layers = ["parcels"], BoundingBox = "-13636000,4538000,-13614000,4552000", Width = 256, Height = 256 },
            cancellationToken);
        var featureInfo = await client.GetFeatureInfoAsync(
            "parcels",
            new WmsGetFeatureInfoRequest
            {
                Layers = ["parcels"],
                BoundingBox = "-13636000,4538000,-13614000,4552000",
                Width = 256,
                Height = 256,
                Column = 128,
                Row = 64,
            },
            cancellationToken);

        await output.WriteLineAsync(
            $"[WMS] v{caps.Version} title={caps.Title} mapBytes={image.Data.Length} featureId={featureInfo.Json!.Value.GetProperty("features")[0].GetProperty("id").GetInt32()}",
            cancellationToken);
    }

    private static async Task<int> RunWmtsAsync(TextWriter output, CancellationToken cancellationToken)
    {
        using var http = InProcessMockHandler.CreateClient(RouteWmtsRequest);
        IHonuaWmtsClient client = new HonuaWmtsClient(http);

        var caps = await client.GetCapabilitiesAsync("basemap", cancellationToken);
        var tile = await client.GetTileAsync(
            "basemap",
            new WmtsGetTileRequest { Layer = "basemap", TileMatrixSet = "WebMercatorQuad", TileMatrix = "0", TileRow = 0, TileCol = 0 },
            cancellationToken);

        await output.WriteLineAsync(
            $"[WMTS] v{caps.Version} layer={caps.Layers[0].Identifier} tileBytes={tile.Data.Length}",
            cancellationToken);

        return tile.Data.Length;
    }

    private static HttpResponseMessage RouteMapServerRequest(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path.EndsWith("/MapServer", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Json("""{"mapName":"Parcels","layers":[{"id":0,"name":"Parcels","defaultVisibility":true}]}""");
        }

        if (path.EndsWith("/MapServer/export", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Binary([0x89, 0x50, 0x4E, 0x47], "image/png");
        }

        if (path.EndsWith("/MapServer/identify", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Json("""{"results":[{"layerId":0,"layerName":"Parcels","value":"P-1","displayFieldName":"PARCEL_ID","attributes":{"PARCEL_ID":"P-1"}}]}""");
        }

        if (path.EndsWith("/MapServer/find", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Json("""{"results":[{"layerId":0,"layerName":"Parcels","foundFieldName":"OWNER","value":"Harbor","attributes":{"OWNER":"Harbor"}}]}""");
        }

        if (path.EndsWith("/MapServer/legend", StringComparison.Ordinal))
        {
            return InProcessMockHandler.Json("""{"layers":[{"layerId":0,"layerName":"Parcels","legend":[{"label":"Residential","contentType":"image/png","imageData":"AAAA","height":24,"width":24}]}]}""");
        }

        return InProcessMockHandler.Binary([1, 2, 3, 4], "image/png");
    }

    private static HttpResponseMessage RouteWmsRequest(HttpRequestMessage request)
    {
        var query = request.RequestUri!.Query;
        if (query.Contains("REQUEST=GetCapabilities", StringComparison.OrdinalIgnoreCase))
        {
            return InProcessMockHandler.Xml("""
                <?xml version="1.0" encoding="UTF-8"?>
                <WMS_Capabilities version="1.3.0" xmlns="http://www.opengis.net/wms">
                  <Service><Title>Honua Parcels WMS</Title></Service>
                  <Capability>
                    <Request>
                      <GetMap><Format>image/png</Format></GetMap>
                      <GetFeatureInfo><Format>application/json</Format></GetFeatureInfo>
                    </Request>
                    <Layer queryable="1"><Name>parcels</Name><Title>Parcels</Title><CRS>EPSG:3857</CRS></Layer>
                  </Capability>
                </WMS_Capabilities>
                """);
        }

        if (query.Contains("REQUEST=GetFeatureInfo", StringComparison.OrdinalIgnoreCase))
        {
            return InProcessMockHandler.Json("""{"type":"FeatureCollection","features":[{"type":"Feature","id":7,"properties":{"owner":"Harbor"}}]}""");
        }

        return InProcessMockHandler.Binary([0x89, 0x50, 0x4E, 0x47], "image/png");
    }

    private static HttpResponseMessage RouteWmtsRequest(HttpRequestMessage request)
    {
        if (request.RequestUri!.Query.Contains("REQUEST=GetCapabilities", StringComparison.OrdinalIgnoreCase))
        {
            return InProcessMockHandler.Xml("""
                <?xml version="1.0" encoding="UTF-8"?>
                <Capabilities xmlns="http://www.opengis.net/wmts/1.0" xmlns:ows="http://www.opengis.net/ows/1.1" version="1.0.0">
                  <ows:ServiceIdentification><ows:Title>Honua WMTS</ows:Title></ows:ServiceIdentification>
                  <Contents>
                    <Layer>
                      <ows:Identifier>basemap</ows:Identifier><ows:Title>Basemap</ows:Title>
                      <Style isDefault="true"><ows:Identifier>default</ows:Identifier></Style>
                      <Format>image/png</Format>
                      <TileMatrixSetLink><TileMatrixSet>WebMercatorQuad</TileMatrixSet></TileMatrixSetLink>
                    </Layer>
                    <TileMatrixSet>
                      <ows:Identifier>WebMercatorQuad</ows:Identifier>
                      <ows:SupportedCRS>urn:ogc:def:crs:EPSG::3857</ows:SupportedCRS>
                      <TileMatrix>
                        <ows:Identifier>0</ows:Identifier><ScaleDenominator>559082264.0287178</ScaleDenominator>
                        <TopLeftCorner>-20037508.34278925 20037508.34278925</TopLeftCorner>
                        <TileWidth>256</TileWidth><TileHeight>256</TileHeight><MatrixWidth>1</MatrixWidth><MatrixHeight>1</MatrixHeight>
                      </TileMatrix>
                    </TileMatrixSet>
                  </Contents>
                </Capabilities>
                """);
        }

        return InProcessMockHandler.Binary([1, 2, 3, 4], "image/png");
    }
}
