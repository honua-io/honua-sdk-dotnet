// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using System.Text.Json;
using Honua.Sdk.Geometry.Vector;
using Honua.Sdk.Testing;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Tests;

public sealed class VectorPayloadReaderTests
{
    [Fact]
    public async Task GeoServicesJsonReader_ParsesFeaturesIntoNtsGeometry()
    {
        const string json = """
            {
              "objectIdFieldName": "OBJECTID",
              "spatialReference": { "wkid": 4326 },
              "features": [
                {
                  "attributes": { "OBJECTID": 42, "name": "Ala Moana" },
                  "geometry": { "x": -157.842, "y": 21.291 }
                }
              ],
              "exceededTransferLimit": true
            }
            """;

        var result = await VectorPayloadReaders.ReadAsync(ToStream(json), VectorPayloadFormat.GeoServicesJson);

        Assert.Equal(VectorPayloadFormat.GeoServicesJson, result.Format);
        Assert.Equal("OBJECTID", result.ObjectIdFieldName);
        Assert.True(result.HasMoreResults);
        var feature = Assert.Single(result.Features);
        Assert.Equal("42", feature.Id);
        Assert.Equal("Ala Moana", feature.Attributes["name"].GetString());
        var point = Assert.IsType<Point>(feature.Geometry);
        Assert.Equal(4326, point.SRID);
        Assert.Equal(-157.842, point.X, 3);
        Assert.Equal(21.291, point.Y, 3);
    }

    [Fact]
    public async Task GeoJsonReader_ParsesFeatureCollectionIntoNtsGeometry()
    {
        const string json = """
            {
              "type": "FeatureCollection",
              "numberMatched": 2,
              "numberReturned": 1,
              "bbox": [-158, 21, -157, 22],
              "links": [
                { "rel": "next", "href": "http://localhost/next", "type": "application/geo+json" }
              ],
              "features": [
                {
                  "type": "Feature",
                  "id": "parks.1",
                  "properties": { "name": "Kapiolani" },
                  "geometry": {
                    "type": "LineString",
                    "coordinates": [[-157.82, 21.27], [-157.81, 21.28]]
                  }
                }
              ]
            }
            """;

        var result = await VectorPayloadReaders.ReadAsync(ToStream(json), VectorPayloadFormat.GeoJson);

        Assert.Equal(VectorPayloadFormat.GeoJson, result.Format);
        Assert.Equal(2, result.NumberMatched);
        Assert.Equal(1, result.NumberReturned);
        Assert.True(result.HasMoreResults);
        Assert.NotNull(result.Extent);
        var feature = Assert.Single(result.Features);
        Assert.Equal("parks.1", feature.Id);
        Assert.Equal("Kapiolani", feature.Attributes["name"].GetString());
        var line = Assert.IsType<LineString>(feature.Geometry);
        Assert.Equal(2, line.NumPoints);
    }

    [Theory]
    [InlineData("known", 3857, 3857)]
    [InlineData("known", 102100, 3857)]
    [InlineData("known", 102113, 3857)]
    [InlineData("legacy", 102100, 3857)]
    [InlineData("wkt", 0, 0)]
    [InlineData("unknown", 0, 0)]
    [InlineData("mixed", 0, 0)]
    public async Task GeoJsonReader_PreservesProcessArtifactCoordinateFrame(string state, int srid, int expectedSrid)
    {
        var reference = state switch
        {
            "legacy" => $$"""{"latestWkid":null,"wkid":"{{srid}}"}""",
            "wkt" => """{"wkt":"LOCAL_CS[\"fixture grid\"]"}""",
            "known" => $$"""{"schemaVersion":"honua.feature-crs/v1","state":"known","srid":{{srid}}}""",
            _ => $$"""{"schemaVersion":"honua.feature-crs/v1","state":"{{state}}"}"""
        };
        var legacyCrs = state is "legacy" or "wkt" ? "null" : """{"type":"name","properties":{"name":"EPSG:4326"}}""";
        var json = $$"""
            {
              "type": "Feature",
              "id": 5,
              "honua:spatialReference": {{reference}},
              "crs": {{legacyCrs}},
              "properties": { "note": null, "label": "" },
              "geometry": {
                "type": "Polygon",
                "coordinates": [[[11000,12500],[11020,12500],[11000,12520],[11000,12500]]]
              }
            }
            """;

        var options = new VectorPayloadReadOptions
        {
            GeometryFactory = new GeometryFactory(new PrecisionModel(), 4326)
        };
        var result = await VectorPayloadReaders.ReadAsync(ToStream(json), VectorPayloadFormat.GeoJson, options);

        Assert.Equal(state == "wkt" ? "LOCAL_CS[\"fixture grid\"]" : expectedSrid > 0 ? "EPSG:3857" : null, result.Crs);
        var feature = Assert.Single(result.Features);
        Assert.Equal("5", feature.Id);
        Assert.Equal(JsonValueKind.Null, feature.Attributes["note"].ValueKind);
        Assert.Equal("", feature.Attributes["label"].GetString());
        var polygon = Assert.IsType<Polygon>(feature.Geometry);
        Assert.Equal(expectedSrid, polygon.SRID);
        Assert.Equal(200, polygon.Area);
        Assert.Equal(11000, polygon.EnvelopeInternal.MinX);
        Assert.Equal(12520, polygon.EnvelopeInternal.MaxY);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task GeoJsonReader_UsesLegacyFrameWhenCrsNameIsBlank(string name)
    {
        var json = $$"""
            {
              "type": "Feature",
              "crs": {"properties": {"name": {{JsonSerializer.Serialize(name)}} } },
              "honua:spatialReference": {"wkid": 3857},
              "properties": {},
              "geometry": {"type": "Point", "coordinates": [11000, 12500]}
            }
            """;
        var options = new VectorPayloadReadOptions { GeometryFactory = new GeometryFactory(new PrecisionModel(), 4326) };
        var result = await VectorPayloadReaders.ReadAsync(ToStream(json), VectorPayloadFormat.GeoJson, options);

        Assert.Equal("EPSG:3857", result.Crs);
        Assert.Equal(3857, Assert.IsType<Point>(Assert.Single(result.Features).Geometry).SRID);
    }

    private const string AuthorityOrderedParkGml = """
        <?xml version="1.0" encoding="UTF-8"?>
        <wfs:FeatureCollection
            xmlns:wfs="http://www.opengis.net/wfs/2.0"
            xmlns:gml="http://www.opengis.net/gml/3.2"
            xmlns:honua="https://honua.io/schemas/test"
            numberMatched="1"
            numberReturned="1">
          <wfs:member>
            <honua:park gml:id="parks.1">
              <honua:name>Kapiolani</honua:name>
              <honua:rating>5</honua:rating>
              <honua:shape>
                <gml:Point srsName="http://www.opengis.net/def/crs/EPSG/0/4326">
                  <gml:pos>21.267 -157.819</gml:pos>
                </gml:Point>
              </honua:shape>
            </honua:park>
          </wfs:member>
        </wfs:FeatureCollection>
        """;

    [Fact]
    public async Task GmlReader_ParsesWfsMembersIntoNtsGeometry()
    {
        var result = await VectorPayloadReaders.ReadAsync(ToStream(AuthorityOrderedParkGml), VectorPayloadFormat.Gml);

        Assert.Equal(VectorPayloadFormat.Gml, result.Format);
        Assert.Equal(1, result.NumberMatched);
        Assert.Equal(1, result.NumberReturned);
        var feature = Assert.Single(result.Features);
        Assert.Equal("parks.1", feature.Id);
        Assert.Equal("park", feature.NativeTypeName);
        Assert.Equal("Kapiolani", feature.Attributes["name"].GetString());
        Assert.Equal(5, feature.Attributes["rating"].GetInt32());
        var point = Assert.IsType<Point>(feature.Geometry);
        Assert.Equal(4326, point.SRID);
    }

    [Fact]
    public Task GmlReader_AuthorityCrsUri_ReadsLatitudeBeforeLongitude()
        => ExpectedFailure.WaitingOnAsync("#775", "Actual:   21.26699", async () =>
        {
            var result = await VectorPayloadReaders.ReadAsync(ToStream(AuthorityOrderedParkGml), VectorPayloadFormat.Gml);

            var point = Assert.IsType<Point>(Assert.Single(result.Features).Geometry);
            Assert.Equal(-157.819, point.X, 3);
            Assert.Equal(21.267, point.Y, 3);
        });

    [Fact]
    public async Task GmlReader_LeadingZeroAndPlusNumericAttributes_PreservedAsStringsWithoutCrashing()
    {
        // ZIP/FIPS/GEOID-style codes parse as .NET numbers but are NOT strict JSON numbers.
        // Re-emitting them as JSON number literals previously threw JsonReaderException and
        // aborted the whole feature-collection read. They must round-trip as strings, while
        // genuine numbers stay numeric.
        const string gml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <wfs:FeatureCollection
                xmlns:wfs="http://www.opengis.net/wfs/2.0"
                xmlns:gml="http://www.opengis.net/gml/3.2"
                xmlns:honua="https://honua.io/schemas/test"
                numberMatched="1"
                numberReturned="1">
              <wfs:member>
                <honua:place gml:id="places.1">
                  <honua:zip>01234</honua:zip>
                  <honua:fips>+5</honua:fips>
                  <honua:pop>5000</honua:pop>
                  <honua:area>12.5</honua:area>
                  <honua:shape>
                    <gml:Point srsName="http://www.opengis.net/def/crs/EPSG/0/4326">
                      <gml:pos>21.267 -157.819</gml:pos>
                    </gml:Point>
                  </honua:shape>
                </honua:place>
              </wfs:member>
            </wfs:FeatureCollection>
            """;

        var result = await VectorPayloadReaders.ReadAsync(ToStream(gml), VectorPayloadFormat.Gml);

        var feature = Assert.Single(result.Features);
        Assert.Equal(JsonValueKind.String, feature.Attributes["zip"].ValueKind);
        Assert.Equal("01234", feature.Attributes["zip"].GetString());
        Assert.Equal(JsonValueKind.String, feature.Attributes["fips"].ValueKind);
        Assert.Equal("+5", feature.Attributes["fips"].GetString());
        Assert.Equal(JsonValueKind.Number, feature.Attributes["pop"].ValueKind);
        Assert.Equal(5000, feature.Attributes["pop"].GetInt32());
        Assert.Equal(JsonValueKind.Number, feature.Attributes["area"].ValueKind);
        Assert.Equal(12.5, feature.Attributes["area"].GetDouble(), 3);
    }

    [Fact]
    public async Task GeoJsonReader_Parses3DBbox_MapsHorizontalExtentIgnoringElevation()
    {
        // RFC 7946 section 5: a 3D bbox is [west, south, minElev, east, north, maxElev].
        const string json = """
            {
              "type": "FeatureCollection",
              "bbox": [-158, 21, 0, -157, 22, 1500],
              "features": []
            }
            """;

        var result = await VectorPayloadReaders.ReadAsync(ToStream(json), VectorPayloadFormat.GeoJson);

        Assert.NotNull(result.Extent);
        Assert.Equal(-158, result.Extent!.MinX, 6); // west
        Assert.Equal(-157, result.Extent.MaxX, 6);  // east
        Assert.Equal(21, result.Extent.MinY, 6);    // south
        Assert.Equal(22, result.Extent.MaxY, 6);    // north
    }

    [Fact]
    public async Task GeoJsonReader_Parses2DBbox_Unchanged()
    {
        const string json = """
            {
              "type": "FeatureCollection",
              "bbox": [-158, 21, -157, 22],
              "features": []
            }
            """;

        var result = await VectorPayloadReaders.ReadAsync(ToStream(json), VectorPayloadFormat.GeoJson);

        Assert.NotNull(result.Extent);
        Assert.Equal(-158, result.Extent!.MinX, 6);
        Assert.Equal(-157, result.Extent.MaxX, 6);
        Assert.Equal(21, result.Extent.MinY, 6);
        Assert.Equal(22, result.Extent.MaxY, 6);
    }

    [Fact]
    public async Task GmlReader_UrnGeographicCrs_SwapsAxesToLonLat()
    {
        // urn:ogc:def:crs:EPSG::4326 mandates lat,lon axis order; the pos below is
        // "lat lon" (21.267 -157.819) and must come back as lon,lat (X=-157.819).
        const string gml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <wfs:FeatureCollection
                xmlns:wfs="http://www.opengis.net/wfs/2.0"
                xmlns:gml="http://www.opengis.net/gml/3.2"
                xmlns:honua="https://honua.io/schemas/test"
                numberMatched="1"
                numberReturned="1">
              <wfs:member>
                <honua:park gml:id="parks.1">
                  <honua:shape>
                    <gml:Point srsName="urn:ogc:def:crs:EPSG::4326">
                      <gml:pos>21.267 -157.819</gml:pos>
                    </gml:Point>
                  </honua:shape>
                </honua:park>
              </wfs:member>
            </wfs:FeatureCollection>
            """;

        var result = await VectorPayloadReaders.ReadAsync(ToStream(gml), VectorPayloadFormat.Gml);

        var point = Assert.IsType<Point>(Assert.Single(result.Features).Geometry);
        Assert.Equal(4326, point.SRID);
        Assert.Equal(-157.819, point.X, 3); // longitude, western hemisphere
        Assert.Equal(21.267, point.Y, 3);   // latitude, northern hemisphere
    }

    [Fact]
    public async Task GmlReader_NonUrnGeographicCrs_DoesNotSwapAxes()
    {
        // The short EPSG:4326 form is interpreted as lon,lat and must NOT be swapped.
        const string gml = """
            <?xml version="1.0" encoding="UTF-8"?>
            <wfs:FeatureCollection
                xmlns:wfs="http://www.opengis.net/wfs/2.0"
                xmlns:gml="http://www.opengis.net/gml/3.2"
                xmlns:honua="https://honua.io/schemas/test"
                numberMatched="1"
                numberReturned="1">
              <wfs:member>
                <honua:park gml:id="parks.1">
                  <honua:shape>
                    <gml:Point srsName="EPSG:4326">
                      <gml:pos>-157.819 21.267</gml:pos>
                    </gml:Point>
                  </honua:shape>
                </honua:park>
              </wfs:member>
            </wfs:FeatureCollection>
            """;

        var result = await VectorPayloadReaders.ReadAsync(ToStream(gml), VectorPayloadFormat.Gml);

        var point = Assert.IsType<Point>(Assert.Single(result.Features).Geometry);
        Assert.Equal(-157.819, point.X, 3);
        Assert.Equal(21.267, point.Y, 3);
    }

    [Fact]
    public async Task GeoServicesJsonReader_WebMercatorWkid_MapsToEpsg3857()
    {
        const string json = """
            {
              "spatialReference": { "wkid": 102100 },
              "features": [
                { "attributes": { "OBJECTID": 1 }, "geometry": { "x": -17578142.0, "y": 2428724.0 } }
              ]
            }
            """;

        var result = await VectorPayloadReaders.ReadAsync(ToStream(json), VectorPayloadFormat.GeoServicesJson);

        Assert.Equal("EPSG:3857", result.Crs);
        Assert.Equal("EPSG:3857", Assert.Single(result.Features).Crs);
    }

    [Theory]
    [InlineData("3857", "4326", "EPSG:3857")]
    [InlineData("\"3857\"", "4326", "EPSG:3857")]
    [InlineData("0", "\"4326\"", "EPSG:4326")]
    [InlineData("\"invalid\"", "-1", "LOCAL_CS[\"Local grid\"]")]
    public async Task GeoServicesJsonReader_SelectsFirstUsableSpatialReference(string latest, string wkid, string expected)
    {
        var json = $$"""
            {
              "spatialReference": { "latestWkid": {{latest}}, "wkid": {{wkid}}, "wkt": "LOCAL_CS[\"Local grid\"]" },
              "features": []
            }
            """;

        var result = await VectorPayloadReaders.ReadAsync(ToStream(json), VectorPayloadFormat.GeoServicesJson);

        Assert.Equal(expected, result.Crs);
    }

    [Theory]
    [InlineData(53034, "ESRI:53034")]
    [InlineData(54009, "ESRI:54009")]
    [InlineData(102003, "ESRI:102003")]
    public async Task GeoServicesJsonReader_NonEpsgWkid_UsesProjAuthorityName(int wkid, string expectedCrs)
    {
        var json = $$"""
            {
              "spatialReference": { "wkid": {{wkid}} },
              "features": [
                { "attributes": { "OBJECTID": 1 }, "geometry": { "x": 0.0, "y": 0.0 } }
              ]
            }
            """;

        var result = await VectorPayloadReaders.ReadAsync(ToStream(json), VectorPayloadFormat.GeoServicesJson);

        Assert.Equal(expectedCrs, result.Crs);
        Assert.Equal(expectedCrs, Assert.Single(result.Features).Crs);
    }

    [Fact]
    public async Task GeoServicesJsonReader_StandardEpsgWkid_UsesEpsgAuthority()
    {
        const string json = """
            {
              "spatialReference": { "wkid": 4326 },
              "features": [
                { "attributes": { "OBJECTID": 1 }, "geometry": { "x": -157.8, "y": 21.3 } }
              ]
            }
            """;

        var result = await VectorPayloadReaders.ReadAsync(ToStream(json), VectorPayloadFormat.GeoServicesJson);

        Assert.Equal("EPSG:4326", result.Crs);
    }

    private static Stream ToStream(string payload)
        => new MemoryStream(Encoding.UTF8.GetBytes(payload));
}
