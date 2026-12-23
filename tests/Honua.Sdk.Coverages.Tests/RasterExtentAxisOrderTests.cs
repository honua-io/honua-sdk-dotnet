// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Web;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Coverages.Wcs;
using Honua.Sdk.Testing;
using Xunit;

namespace Honua.Sdk.Coverages.Tests;

public sealed class RasterExtentAxisOrderTests
{
    private const string LatitudeFirstCrs = "http://www.opengis.net/def/crs/EPSG/0/4269";

    private static readonly SpatialDataSource Dem = new() { ServiceId = "dem", CollectionId = "dem" };

    [Fact]
    public async Task WcsExtent_PutsLongitudeInXAndReturnsToTheServerOrder()
    {
        var (client, sent) = Create(
            http => new HonuaWcsClient(http, new HonuaWcsClientOptions()),
            RecordingHttpMessageHandler.XmlResponse($"""
                <wcs:CoverageDescriptions xmlns:wcs="http://www.opengis.net/wcs/2.0" xmlns:gml="http://www.opengis.net/gml/3.2">
                  <wcs:CoverageDescription gml:id="dem">
                    <gml:boundedBy><gml:Envelope srsName="{LatitudeFirstCrs}"><gml:lowerCorner>21 -158</gml:lowerCorner><gml:upperCorner>22 -157</gml:upperCorner></gml:Envelope></gml:boundedBy>
                    <wcs:CoverageId>dem</wcs:CoverageId>
                  </wcs:CoverageDescription>
                </wcs:CoverageDescriptions>
                """));

        await AssertRoundTripAsync(client, sent, ("BBOX", "BBOXCRS"));
    }

    [Fact]
    public async Task OgcCoverageExtent_PutsLongitudeInXAndReturnsToTheServerOrder()
    {
        var (client, sent) = Create(
            http => new HonuaOgcCoveragesClient(http, new HonuaCoveragesClientOptions()),
            RecordingHttpMessageHandler.JsonResponse($$"""
                { "id": "dem", "extent": { "spatial": { "crs": "{{LatitudeFirstCrs}}", "bbox": [[21, -158, 22, -157]] } } }
                """));

        await AssertRoundTripAsync(client, sent, ("bbox", "bbox-crs"));
    }

    private static (IHonuaRasterDataClient Client, List<Uri> Sent) Create(
        Func<HttpClient, IHonuaRasterDataClient> create, HttpResponseMessage metadata)
    {
        var sent = new List<Uri>();
        var http = new HttpClient(new MockHttpHandler(request =>
        {
            sent.Add(request.RequestUri!);
            var isCoverage = request.RequestUri!.Query.Contains("bbox", StringComparison.OrdinalIgnoreCase);
            return Task.FromResult(isCoverage
                ? RecordingHttpMessageHandler.BinaryResponse(RecordingHttpMessageHandler.MinimalGeoTiffBytes(), "image/tiff")
                : metadata);
        })) { BaseAddress = new Uri("http://localhost:5000") };
        return (create(http), sent);
    }

    private static async Task AssertRoundTripAsync(
        IHonuaRasterDataClient client, List<Uri> sent, (string Box, string Crs) parameters)
    {
        var metadata = await client.GetRasterMetadataAsync(new RasterMetadataRequest { Source = Dem, IncludeBands = false });
        var extent = metadata.Extent!;
        Assert.Equal((-158, 21, -157, 22), (extent.MinX, extent.MinY, extent.MaxX, extent.MaxY));

        await using var window = await client.ReadWindowAsync(new RasterWindowReadRequest
        {
            Source = Dem,
            Extent = extent,
            Width = 8,
            Height = 8,
            Format = RasterWindowFormat.GeoTiff,
        });

        var query = HttpUtility.ParseQueryString(sent[^1].Query);
        Assert.Equal("21,-158,22,-157", query[parameters.Box]);
        Assert.Equal(LatitudeFirstCrs, query[parameters.Crs]);
    }
}
