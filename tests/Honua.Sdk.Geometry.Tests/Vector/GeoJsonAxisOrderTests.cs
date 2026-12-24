// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using Honua.Sdk.Geometry.Vector;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Tests.Vector;

public sealed class GeoJsonAxisOrderTests
{
    [Theory]
    [InlineData("http://www.opengis.net/def/crs/EPSG/0/4326", 4326)]
    [InlineData("<http://www.opengis.net/def/crs/EPSG/0/4269>", 4269)]
    [InlineData("urn:ogc:def:crs:EPSG::4258", 4258)]
    public async Task LatitudeFirstResponseCrs_IsReadAsLongitudeLatitude(string crs, int srid)
    {
        var result = await ReadAsync("[21, -158, 22, -157]", "[21.3, -157.8]", crs);

        var feature = Assert.Single(result.Features);
        Assert.Equal(new Coordinate(-157.8, 21.3), feature.Geometry!.Coordinate);
        Assert.Equal(srid, feature.Geometry.SRID);
        Assert.Equal(-157.8, feature.GeometryJson!.Value.GetProperty("coordinates")[0].GetDouble());
        Assert.Equal(new Envelope(-158, -157, 21, 22), result.Extent);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("EPSG:4326")]
    [InlineData("http://www.opengis.net/def/crs/OGC/1.3/CRS84")]
    public async Task LongitudeFirstResponseCrs_KeepsDocumentOrder(string? crs)
    {
        var result = await ReadAsync("[-158, 21, -157, 22]", "[-157.8, 21.3]", crs);

        Assert.Equal(new Coordinate(-157.8, 21.3), Assert.Single(result.Features).Geometry!.Coordinate);
        Assert.Equal(new Envelope(-158, -157, 21, 22), result.Extent);
    }

    [Theory]
    [InlineData("[177, -20, -178, -16]", null)]
    [InlineData("[177, -20, 0, -178, -16, 100]", null)]
    [InlineData("[-20, 177, -16, -178]", "http://www.opengis.net/def/crs/EPSG/0/4326")]
    public async Task BboxAcrossTheAntimeridian_StaysNarrow(string bbox, string? crs)
        => Assert.Equal(new Envelope(177, 182, -20, -16), (await ReadAsync(bbox, "[178, -18]", crs)).Extent);

    [Fact]
    public async Task ExtentAcrossTheAntimeridian_FindsItsOwnFeatures()
        => Assert.Single((await ReadAsync("[177, -20, -178, -16]", "[-179, -18]", crs: null, new() { Bounds = new Envelope(177, 182, -20, -16) })).Features);

    private static async Task<VectorPayloadFeatureSet> ReadAsync(
        string bbox, string coordinates, string? crs, VectorPayloadQuery? query = null)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes($$"""
            {
              "type": "FeatureCollection",
              "bbox": {{bbox}},
              "features": [
                { "type": "Feature", "properties": {}, "geometry": { "type": "Point", "coordinates": {{coordinates}} } }
              ]
            }
            """));
        return await VectorPayloadReaders.ReadAsync(
            stream, VectorPayloadFormat.GeoJson, new VectorPayloadReadOptions { CoordinateCrs = crs, Query = query });
    }
}
