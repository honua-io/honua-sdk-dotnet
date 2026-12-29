// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Web;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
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

    [Theory]
    [InlineData(LatitudeFirstCrs, "199 399", "-0.005 0", "0 0.0025")]
    [InlineData(LatitudeFirstCrs, "399 199", "0 0.0025", "-0.005 0")]
    [InlineData("http://www.opengis.net/def/crs/OGC/1.3/CRS84", "399 199", "0.0025 0", "0 -0.005")]
    public async Task WcsGrid_WidthAndCellSizesFollowTheColumns(string crs, string high, string firstVector, string secondVector)
    {
        var corners = crs == LatitudeFirstCrs ? ("21 -158", "22 -157") : ("-158 21", "-157 22");
        var (client, _) = Create(
            http => new HonuaWcsClient(http, new HonuaWcsClientOptions()),
            RecordingHttpMessageHandler.XmlResponse($"""
                <wcs:CoverageDescriptions xmlns:wcs="http://www.opengis.net/wcs/2.0" xmlns:gml="http://www.opengis.net/gml/3.2">
                  <wcs:CoverageDescription gml:id="dem">
                    <gml:boundedBy><gml:Envelope srsName="{crs}"><gml:lowerCorner>{corners.Item1}</gml:lowerCorner><gml:upperCorner>{corners.Item2}</gml:upperCorner></gml:Envelope></gml:boundedBy>
                    <wcs:CoverageId>dem</wcs:CoverageId>
                    <gml:domainSet><gml:RectifiedGrid dimension="2">
                      <gml:limits><gml:GridEnvelope><gml:low>0 0</gml:low><gml:high>{high}</gml:high></gml:GridEnvelope></gml:limits>
                      <gml:offsetVector srsName="{crs}">{firstVector}</gml:offsetVector>
                      <gml:offsetVector srsName="{crs}">{secondVector}</gml:offsetVector>
                    </gml:RectifiedGrid></gml:domainSet>
                  </wcs:CoverageDescription>
                </wcs:CoverageDescriptions>
                """));

        var metadata = await client.GetRasterMetadataAsync(new RasterMetadataRequest { Source = Dem, IncludeBands = false });

        Assert.Equal((400, 200), (metadata.Width, metadata.Height));
        Assert.Equal((0.0025, 0.005), (metadata.CellSizeX, metadata.CellSizeY));
    }

    [Fact]
    public async Task OgcCoverageExtent_WithoutItsCrs_IsLongitudeAndLatitude()
    {
        var (client, _) = Create(
            http => new HonuaOgcCoveragesClient(http, new HonuaCoveragesClientOptions()),
            RecordingHttpMessageHandler.JsonResponse("""
                {
                  "id": "dem",
                  "storageCrs": "http://www.opengis.net/def/crs/EPSG/0/32604",
                  "extent": { "spatial": { "bbox": [[-158, 21, -157, 22]] } }
                }
                """));

        var extent = (await client.GetRasterMetadataAsync(new RasterMetadataRequest { Source = Dem, IncludeBands = false })).Extent!;

        Assert.Equal((-158, 22, "http://www.opengis.net/def/crs/OGC/1.3/CRS84"), (extent.MinX, extent.MaxY, extent.Crs));
    }

    [Fact]
    public async Task OgcCoverageAxes_LatitudeFirst_GiveTheCellSizesOfXAndY()
    {
        var (client, _) = Create(
            http => new HonuaOgcCoveragesClient(http, new HonuaCoveragesClientOptions()),
            RecordingHttpMessageHandler.JsonResponse($$"""
                { "id": "dem", "domainset": { "generalGrid": { "srsName": "{{LatitudeFirstCrs}}", "axis": [{ "resolution": 0.005 }, { "resolution": 0.0025 }] } } }
                """));

        var metadata = await client.GetRasterMetadataAsync(new RasterMetadataRequest { Source = Dem, IncludeBands = false });

        Assert.Equal((0.0025, 0.005), (metadata.CellSizeX, metadata.CellSizeY));
    }

    public static TheoryData<string, RasterWindowReadRequest> UnsupportedOptions => new()
    {
        { "Average", Window with { ResamplingMethod = RasterResamplingMethod.Average } },
        { "NoData", Window with { NoData = "-9999" } },
        { "Selector", Window with { Selector = JsonElement.Parse("""{"item":1}""") } },
    };

    [Theory]
    [MemberData(nameof(UnsupportedOptions))]
    public async Task WindowOption_TheServiceDoesNotHave_IsRefusedByName(string name, RasterWindowReadRequest request)
    {
        IHonuaRasterDataClient[] clients =
        [
            Create(http => new HonuaWcsClient(http, new HonuaWcsClientOptions()), RecordingHttpMessageHandler.XmlResponse("<a/>")).Client,
            Create(http => new HonuaOgcCoveragesClient(http, new HonuaCoveragesClientOptions()), RecordingHttpMessageHandler.JsonResponse("{}")).Client,
        ];

        foreach (var client in clients)
        {
            var refusal = await Assert.ThrowsAsync<NotSupportedException>(() => client.ReadWindowAsync(request));
            Assert.Contains(name, refusal.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task OgcCoverageWindow_NearestResampling_IsRefused()
        => await Assert.ThrowsAsync<NotSupportedException>(() => Create(
                http => new HonuaOgcCoveragesClient(http, new HonuaCoveragesClientOptions()), RecordingHttpMessageHandler.JsonResponse("{}"))
            .Client.ReadWindowAsync(Window with { ResamplingMethod = RasterResamplingMethod.Nearest }));

    private static RasterWindowReadRequest Window => new()
    {
        Source = Dem,
        Extent = new FeatureBoundingBox { MinX = 0, MinY = 0, MaxX = 1, MaxY = 1 },
        Width = 8,
        Height = 8,
    };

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
        }))
        { BaseAddress = new Uri("http://localhost:5000") };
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
