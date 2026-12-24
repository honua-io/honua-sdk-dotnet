// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text;
using System.Text.Json;
using Honua.Sdk.Geometry.Vector;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Tests.Vector;

public sealed class GmlVectorPayloadReaderTests
{
    private const string LatitudeFirst = "http://www.opengis.net/def/crs/EPSG/0/4326";

    [Theory]
    [InlineData("urn:ogc:def:crs:EPSG::4326")]
    [InlineData("urn:ogc:def:crs:EPSG::4269")]
    [InlineData("http://www.opengis.net/def/crs/EPSG/0/4258")]
    [InlineData(LatitudeFirst)]
    public async Task AuthorityForms_PutLatitudeFirstInGeometriesAndEnvelopes(string crs)
    {
        var result = await ReadAsync($"""
            <gml:boundedBy><gml:Envelope srsName="{crs}"><gml:lowerCorner>21 -158</gml:lowerCorner><gml:upperCorner>22 -157</gml:upperCorner></gml:Envelope></gml:boundedBy>
            <wfs:member><app:Park gml:id="1"><app:shape><gml:Point srsName="{crs}"><gml:pos>21.3 -157.8</gml:pos></gml:Point></app:shape></app:Park></wfs:member>
            """);

        Assert.Equal(new Coordinate(-157.8, 21.3), Assert.Single(result.Features).Geometry!.Coordinate);
        Assert.Equal(new Envelope(-158, -157, 21, 22), result.Extent);
    }

    [Theory]
    [InlineData("EPSG:4326")]
    [InlineData("urn:ogc:def:crs:OGC:1.3:CRS84")]
    public async Task LongitudeFirstForms_KeepDocumentOrder(string crs)
    {
        var result = await ReadAsync($"""
            <gml:boundedBy><gml:Envelope srsName="{crs}"><gml:lowerCorner>-158 21</gml:lowerCorner><gml:upperCorner>-157 22</gml:upperCorner></gml:Envelope></gml:boundedBy>
            <wfs:member><app:Park gml:id="1"><app:shape><gml:Point srsName="{crs}"><gml:pos>-157.8 21.3</gml:pos></gml:Point></app:shape></app:Park></wfs:member>
            """);

        Assert.Equal(new Coordinate(-157.8, 21.3), Assert.Single(result.Features).Geometry!.Coordinate);
        Assert.Equal(new Envelope(-158, -157, 21, 22), result.Extent);
        Assert.Equal(4326, result.Features[0].Geometry!.SRID);
    }

    [Theory]
    [InlineData("urn:ogc:def:crs:EPSG::3006", 3006, true)]
    [InlineData("http://www.opengis.net/def/crs/EPSG/0/3006", 3006, true)]
    [InlineData("urn:ogc:def:crs:EPSG::3035", 3035, true)]
    [InlineData("urn:ogc:def:crs:EPSG::31467", 31467, true)]
    [InlineData("urn:ogc:def:crs:EPSG::2193", 2193, true)]
    [InlineData("urn:ogc:def:crs:EPSG::32661", 32661, true)]
    [InlineData("urn:ogc:def:crs:EPSG::5845", 5845, true)]
    [InlineData("urn:ogc:def:crs:EPSG::32604", 32604, false)]
    [InlineData("urn:ogc:def:crs:EPSG::25832", 25832, false)]
    [InlineData("urn:ogc:def:crs:EPSG::5041", 5041, false)]
    [InlineData("EPSG:3006", 3006, false)]
    public async Task ProjectedSystems_AreReadInTheOrderTheirAuthorityDeclares(string crs, int srid, bool isNorthingFirst)
    {
        var (first, second) = isNorthingFirst ? (6580000, 674000) : (674000, 6580000);
        var result = await ReadAsync($"""
            <gml:boundedBy><gml:Envelope srsName="{crs}"><gml:lowerCorner>{first} {second}</gml:lowerCorner><gml:upperCorner>{first + 1} {second + 1}</gml:upperCorner></gml:Envelope></gml:boundedBy>
            <wfs:member><app:Park gml:id="1"><app:shape><gml:Point srsName="{crs}"><gml:pos>{first} {second}</gml:pos></gml:Point></app:shape></app:Park></wfs:member>
            """);

        var geometry = Assert.Single(result.Features).Geometry!;
        Assert.Equal(new Coordinate(674000, 6580000), geometry.Coordinate);
        Assert.Equal(srid, geometry.SRID);
        Assert.Equal(new Envelope(674000, 674001, 6580000, 6580001), result.Extent);
    }

    [Theory]
    [InlineData("urn:ogc:def:crs,crs:EPSG::4326,crs:EPSG::5773", "21.3 -157.8 12.5", 4326)]
    [InlineData("urn:ogc:def:crs,crs:EPSG:6.12:4326,crs:EPSG:6.12:5773", "21.3 -157.8 12.5", 4326)]
    [InlineData("http://www.opengis.net/def/crs-compound?1=http://www.opengis.net/def/crs/EPSG/0/4326&amp;2=http://www.opengis.net/def/crs/EPSG/0/5773", "21.3 -157.8 12.5", 4326)]
    [InlineData("urn:ogc:def:crs,crs:OGC:1.3:CRS84,crs:EPSG::5773", "-157.8 21.3 12.5", 4326)]
    [InlineData("urn:ogc:def:crs,crs:EPSG::3006,crs:EPSG::5613", "21.3 -157.8 12.5", 3006)]
    [InlineData("urn:ogc:def:crs,crs:EPSG::32604,crs:EPSG::5773", "-157.8 21.3 12.5", 32604)]
    public async Task CompoundNames_AreReadByTheirHorizontalPart(string crs, string position, int srid)
    {
        var result = await ReadAsync(
            $"<wfs:member><app:Well gml:id=\"1\"><app:shape><gml:Point srsName=\"{crs}\"><gml:pos>{position}</gml:pos></gml:Point></app:shape></app:Well></wfs:member>");

        var geometry = Assert.Single(result.Features).Geometry!;
        Assert.Equal((-157.8, 21.3, 12.5), (geometry.Coordinate.X, geometry.Coordinate.Y, geometry.Coordinate.Z));
        Assert.Equal(srid, geometry.SRID);
    }

    [Fact]
    public async Task InnerGeometry_IsReadInTheSystemItNamesItself()
    {
        var result = await ReadShapeAsync($"""
            <gml:MultiPoint srsName="EPSG:3857">
              <gml:pointMember><gml:Point srsName="{LatitudeFirst}"><gml:pos>21.3 -157.8</gml:pos></gml:Point></gml:pointMember>
              <gml:pointMember><gml:Point srsName="{LatitudeFirst}"><gml:pos>21.4 -157.9</gml:pos></gml:Point></gml:pointMember>
            </gml:MultiPoint>
            """);

        Assert.Equal([new Coordinate(-157.8, 21.3), new Coordinate(-157.9, 21.4)], result.Geometry!.Coordinates);
        Assert.Equal((4326, LatitudeFirst), (result.Geometry.SRID, result.Crs));
    }

    [Fact]
    public async Task InnerRing_IsReadInTheOrderOfItsNearestName()
    {
        var result = await ReadShapeAsync($"""
            <gml:Polygon srsName="EPSG:4326"><gml:exterior><gml:LinearRing srsName="{LatitudeFirst}"><gml:posList>21 -158 21 -157 22 -157 21 -158</gml:posList></gml:LinearRing></gml:exterior></gml:Polygon>
            """);

        Assert.Equal(new Envelope(-158, -157, 21, 22), result.Geometry!.EnvelopeInternal);
    }

    [Theory]
    [InlineData("EPSG:3857")]
    [InlineData("EPSG:4326")]
    [InlineData("urn:ogc:def:crs,crs:EPSG::4326,crs:EPSG::5773")]
    public async Task PartsInDifferentSystemsOrOrders_AreRefusedByName(string otherName)
    {
        var refusal = await Assert.ThrowsAsync<FormatException>(() => ReadShapeAsync($"""
            <gml:MultiPoint srsName="{LatitudeFirst}">
              <gml:pointMember><gml:Point><gml:pos>21.3 -157.8</gml:pos></gml:Point></gml:pointMember>
              <gml:pointMember><gml:Point srsName="{otherName}"><gml:pos>-157.9 21.4</gml:pos></gml:Point></gml:pointMember>
            </gml:MultiPoint>
            """));

        Assert.Contains(LatitudeFirst, refusal.Message, StringComparison.Ordinal);
        Assert.Contains(otherName, refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("srsName=\"EPSG:4326\"", "-157.8 21.3")]
    [InlineData("", "21.3 -157.8")]
    public async Task BoundsOfAGeometry_NameTheSystemOnlyOfPositionsWithoutAName(string ownName, string position)
    {
        var result = await ReadAsync($"""
            <gml:boundedBy><gml:Envelope srsName="EPSG:3857"><gml:lowerCorner>0 0</gml:lowerCorner><gml:upperCorner>1 1</gml:upperCorner></gml:Envelope></gml:boundedBy>
            <wfs:member><app:Park gml:id="1"><app:shape><gml:Point {ownName}>
              <gml:boundedBy><gml:Envelope srsName="{LatitudeFirst}"><gml:lowerCorner>21 -158</gml:lowerCorner><gml:upperCorner>22 -157</gml:upperCorner></gml:Envelope></gml:boundedBy>
              <gml:pos>{position}</gml:pos>
            </gml:Point></app:shape></app:Park></wfs:member>
            """);

        var geometry = Assert.Single(result.Features).Geometry!;
        Assert.Equal((-157.8, 21.3, 4326), (geometry.Coordinate.X, geometry.Coordinate.Y, geometry.SRID));
    }

    [Fact]
    public async Task PartWithoutAName_TakesTheCollectionNameBeforeTheOneOfAnotherPart()
        => await Assert.ThrowsAsync<FormatException>(() => ReadAsync($"""
            <gml:boundedBy><gml:Envelope srsName="{LatitudeFirst}"><gml:lowerCorner>21 -158</gml:lowerCorner><gml:upperCorner>22 -157</gml:upperCorner></gml:Envelope></gml:boundedBy>
            <wfs:member><app:Park gml:id="1"><app:shape><gml:MultiPoint>
              <gml:pointMember><gml:Point><gml:pos>21.3 -157.8</gml:pos></gml:Point></gml:pointMember>
              <gml:pointMember><gml:Point srsName="EPSG:3857"><gml:pos>100 200</gml:pos></gml:Point></gml:pointMember>
            </gml:MultiPoint></app:shape></app:Park></wfs:member>
            """));

    [Fact]
    public async Task PartsThatSpellOneSystemInOneOrder_AreReadTogether()
    {
        var result = await ReadShapeAsync($"""
            <gml:MultiPoint srsName="{LatitudeFirst}">
              <gml:pointMember><gml:Point><gml:pos>21.3 -157.8</gml:pos></gml:Point></gml:pointMember>
              <gml:pointMember><gml:Point srsName="http://www.opengis.net/def/crs/EPSG/0/4326"><gml:pos>21.4 -157.9</gml:pos></gml:Point></gml:pointMember>
            </gml:MultiPoint>
            """);

        Assert.Equal([new Coordinate(-157.8, 21.3), new Coordinate(-157.9, 21.4)], result.Geometry!.Coordinates);
    }

    [Fact]
    public async Task GeometryWithoutSrsName_InheritsTheOneOfItsCollectionEnvelope()
    {
        var result = await ReadAsync($"""
            <gml:boundedBy><gml:Envelope srsName="{LatitudeFirst}"><gml:lowerCorner>21 -158</gml:lowerCorner><gml:upperCorner>22 -157</gml:upperCorner></gml:Envelope></gml:boundedBy>
            <wfs:member><app:Park gml:id="1"><app:shape><gml:Point><gml:pos>21.3 -157.8</gml:pos></gml:Point></app:shape></app:Park></wfs:member>
            """);

        var geometry = Assert.Single(result.Features).Geometry!;
        Assert.Equal(new Coordinate(-157.8, 21.3), geometry.Coordinate);
        Assert.Equal(4326, geometry.SRID);
    }

    [Theory]
    [InlineData("<gml:Point><gml:pos>-157.8 21.3 12.5</gml:pos></gml:Point>", 1)]
    [InlineData("<gml:Point srsDimension=\"3\"><gml:pos>-157.8 21.3 12.5</gml:pos></gml:Point>", 1)]
    [InlineData("<gml:LineString><gml:posList>-157.8 21.3 12.5 1 2 3 4 5 6</gml:posList></gml:LineString>", 3)]
    [InlineData("<gml:LineString srsDimension=\"3\"><gml:posList>-157.8 21.3 12.5 1 2 3</gml:posList></gml:LineString>", 2)]
    [InlineData("<gml:LineString><gml:posList count=\"2\">-157.8 21.3 12.5 1 2 3</gml:posList></gml:LineString>", 2)]
    [InlineData("<gml:LineString srsName=\"urn:ogc:def:crs:OGC::CRS84h\"><gml:posList>-157.8 21.3 12.5 1 2 3</gml:posList></gml:LineString>", 2)]
    [InlineData("<gml:LineString srsName=\"EPSG:32604+5703\"><gml:posList>-157.8 21.3 12.5 1 2 3</gml:posList></gml:LineString>", 2)]
    [InlineData("<gml:LineString srsName=\"EPSG:7415\"><gml:posList>-157.8 21.3 12.5 1 2 3</gml:posList></gml:LineString>", 2)]
    [InlineData("<gml:Polygon><gml:exterior><gml:LinearRing><gml:posList>-157.8 21.3 12.5 1 2 3 4 5 6 -157.8 21.3 12.5</gml:posList></gml:LinearRing></gml:exterior></gml:Polygon>", 4)]
    public async Task ThreeValuePositions_KeepTheHeight(string geometryXml, int positions)
    {
        var result = await ReadAsync($"<wfs:member><app:Well gml:id=\"1\"><app:shape>{geometryXml}</app:shape></app:Well></wfs:member>");

        var geometry = Assert.Single(result.Features).Geometry!;
        Assert.Equal(positions, geometry.NumPoints);
        Assert.Equal((-157.8, 21.3, 12.5), (geometry.Coordinate.X, geometry.Coordinate.Y, geometry.Coordinate.Z));
    }

    [Theory]
    [InlineData("<gml:LineString><gml:posList>0 0 1 1 2 2</gml:posList></gml:LineString>", 3)]
    [InlineData("<gml:LineString srsName=\"EPSG:32604\"><gml:posList>0 0 1 1 2 2</gml:posList></gml:LineString>", 3)]
    [InlineData("<gml:Polygon><gml:exterior><gml:LinearRing><gml:posList>0 0 2 0 3 1 2 2 0 2 0 0</gml:posList></gml:LinearRing></gml:exterior></gml:Polygon>", 6)]
    public async Task TwoValuePositions_ThatCouldBeThreeValueOnes_StayFlat(string geometryXml, int positions)
    {
        var result = await ReadAsync($"<wfs:member><app:Well gml:id=\"1\"><app:shape>{geometryXml}</app:shape></app:Well></wfs:member>");

        Assert.Equal(positions, Assert.Single(result.Features).Geometry!.NumPoints);
    }

    [Theory]
    [InlineData("<gml:Point><gml:pos>1</gml:pos></gml:Point>")]
    [InlineData("<gml:LineString srsDimension=\"3\"><gml:posList>1 2 3 4</gml:posList></gml:LineString>")]
    [InlineData("<gml:LineString><gml:posList>1 2 3 4 5</gml:posList></gml:LineString>")]
    public Task PositionsThatDoNotFitTheirDimension_AreRefused(string geometryXml)
        => Assert.ThrowsAsync<FormatException>(() => ReadAsync(
            $"<wfs:member><app:Well gml:id=\"1\"><app:shape>{geometryXml}</app:shape></app:Well></wfs:member>"));

    [Fact]
    public async Task GenericProperties_AreReadByTheirNameAttribute()
    {
        var result = await ReadAsync("""
            <wfs:member>
              <app:Feature gml:id="1">
                <app:property name="zip">96815</app:property>
                <app:property name="city">Honolulu</app:property>
              </app:Feature>
            </wfs:member>
            """);

        var attributes = Assert.Single(result.Features).Attributes;
        Assert.Equal(["zip", "city"], attributes.Keys);
        Assert.Equal(96815, attributes["zip"].GetInt32());
        Assert.Equal("Honolulu", attributes["city"].GetString());
    }

    [Fact]
    public async Task NilRepeatedAndNestedProperties_AreAllKept()
    {
        var result = await ReadAsync("""
            <wfs:member>
              <app:Park gml:id="1" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
                <gml:name>Kapiolani</gml:name>
                <gml:name>Queen's park</gml:name>
                <app:opened><gml:TimeInstant><gml:timePosition>1877-06-11</gml:timePosition></gml:TimeInstant></app:opened>
                <app:closed xsi:nil="true"/>
                <app:gate>north</app:gate>
                <app:gate>south</app:gate>
                <app:owner><app:kind>city</app:kind></app:owner>
              </app:Park>
            </wfs:member>
            """);

        var attributes = Assert.Single(result.Features).Attributes;
        Assert.Equal(["Kapiolani", "Queen's park"], attributes["name"].EnumerateArray().Select(name => name.GetString()));
        Assert.Equal("1877-06-11", attributes["opened"].GetProperty("TimeInstant").GetProperty("timePosition").GetString());
        Assert.Equal(JsonValueKind.Null, attributes["closed"].ValueKind);
        Assert.Equal(["north", "south"], attributes["gate"].EnumerateArray().Select(gate => gate.GetString()));
        Assert.Equal("city", attributes["owner"].GetProperty("kind").GetString());
    }

    [Theory]
    [InlineData("<app:member><app:Park gml:id=\"1\"/></app:member><app:member><app:Park gml:id=\"2\"/></app:member>")]
    [InlineData("<app:featureMembers><app:Park gml:id=\"1\"/><app:Park gml:id=\"2\"/></app:featureMembers>")]
    [InlineData("<wfs:member><wfs:FeatureCollection><wfs:member><app:Park gml:id=\"1\"/></wfs:member><wfs:member><app:Park gml:id=\"2\"/></wfs:member></wfs:FeatureCollection></wfs:member>")]
    [InlineData("<wfs:member><wfs:Tuple><wfs:member><app:Park gml:id=\"1\"/></wfs:member><wfs:member><app:Park gml:id=\"2\"/></wfs:member></wfs:Tuple></wfs:member>")]
    public async Task EveryMemberForm_IsRead(string members)
        => Assert.Equal(["1", "2"], (await ReadAsync(members)).Features.Select(feature => feature.Id));

    [Fact]
    public async Task PropertyCalledMember_StaysAnAttribute()
    {
        var result = await ReadAsync(
            "<wfs:member><app:Team><app:name>Alpha</app:name><app:member>Alice</app:member></app:Team></wfs:member>");

        var attributes = Assert.Single(result.Features).Attributes;
        Assert.Equal(("Alpha", "Alice"), (attributes["name"].GetString(), attributes["member"].GetString()));
    }

    [Fact]
    public async Task SingleFeatureRoot_IsRead()
    {
        var result = await ReadDocumentAsync("""
            <app:Feature xmlns:app="urn:app" xmlns:gml="http://www.opengis.net/gml/3.2" gml:id="7"><app:property name="zip">96815</app:property></app:Feature>
            """);

        var feature = Assert.Single(result.Features);
        Assert.Equal("7", feature.Id);
        Assert.Equal(96815, feature.Attributes["zip"].GetInt32());
    }

    [Theory]
    [InlineData("<app:Road gml:id=\"1\"/>", "Road")]
    [InlineData("<wfs:member xmlns:xlink=\"http://www.w3.org/1999/xlink\" xlink:href=\"#park1\"/>", "#park1")]
    public async Task UnknownMembers_AreRefusedByName(string member, string name)
        => Assert.Contains(name, (await Assert.ThrowsAsync<FormatException>(() => ReadAsync(member))).Message);

    [Fact]
    public async Task UnknownRoot_IsRefusedByName()
    {
        var refusal = await Assert.ThrowsAsync<FormatException>(() => ReadDocumentAsync("<report><line>1</line></report>"));
        Assert.Contains("report", refusal.Message);
    }

    [Fact]
    public Task CollectionThatReportsFeaturesButHoldsNone_IsRefused()
        => Assert.ThrowsAsync<FormatException>(() => ReadAsync("", "numberMatched=\"5\" numberReturned=\"5\""));

    [Fact]
    public async Task HitsResponse_StaysEmpty()
    {
        var result = await ReadAsync("", "numberMatched=\"5\" numberReturned=\"0\"");
        Assert.Empty(result.Features);
        Assert.Equal(5, result.NumberMatched);
    }

    [Theory]
    [InlineData("numberMatched=\"3\" numberReturned=\"1\"", null, true)]
    [InlineData("numberMatched=\"3\" numberReturned=\"1\"", 1, true)]
    [InlineData("numberMatched=\"3\" numberReturned=\"1\"", 2, false)]
    [InlineData("numberMatched=\"unknown\" numberReturned=\"1\"", 0, false)]
    [InlineData("numberMatched=\"1\" numberReturned=\"1\" next=\"\"", 0, false)]
    [InlineData("numberMatched=\"unknown\" numberReturned=\"1\" next=\"http://localhost/next\"", 0, true)]
    [InlineData("numberMatched=\"3\" numberReturned=\"1\" previous=\"http://localhost/previous\"", null, false)]
    public async Task HasMoreResults_CountsFromTheStartIndex(string counts, int? startIndex, bool expected)
    {
        var result = await ReadAsync(
            "<wfs:member><app:Park gml:id=\"1\"/></wfs:member>", counts, new VectorPayloadReadOptions { StartIndex = startIndex });
        Assert.Equal(expected, result.HasMoreResults);
    }

    [Theory]
    [InlineData("<gml:Solid/>", "'Solid'")]
    [InlineData("<gml:Envelope><gml:pos>0 0</gml:pos><gml:pos>1 1</gml:pos></gml:Envelope>", "'Envelope'")]
    [InlineData("<gml:Envelope srsName=\"EPSG:32604\"><gml:lowerCorner>2 0</gml:lowerCorner><gml:upperCorner>1 1</gml:upperCorner></gml:Envelope>", "upperCorner")]
    [InlineData("<gml:MultiGeometry><gml:geometryMember><gml:GeometricComplex/></gml:geometryMember></gml:MultiGeometry>", "'GeometricComplex'")]
    [InlineData("<gml:MultiGeometry><app:part><gml:Point><gml:pos>1 2</gml:pos></gml:Point></app:part></gml:MultiGeometry>", "'part'")]
    [InlineData("<gml:Point><app:place><gml:pos>1 2</gml:pos></app:place></gml:Point>", "'place'")]
    [InlineData("<gml:Polygon><app:ring><gml:LinearRing><gml:posList>0 0 1 0 1 1 0 0</gml:posList></gml:LinearRing></app:ring></gml:Polygon>", "'ring'")]
    [InlineData("<gml:Curve><gml:segments><gml:Clothoid/></gml:segments></gml:Curve>", "'Clothoid'")]
    [InlineData("<gml:Surface><gml:patches><gml:Cone/></gml:patches></gml:Surface>", "'Cone'")]
    [InlineData("""<gml:MultiCurve><gml:curveMember xmlns:xlink="http://www.w3.org/1999/xlink" xlink:href="#c1"/></gml:MultiCurve>""", "'#c1'")]
    public async Task GeometryThatCannotBeRead_IsRefusedByName(string geometry, string name)
        => Assert.Contains(
            name, (await Assert.ThrowsAsync<NotSupportedException>(() => ReadShapeAsync(geometry))).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("<gml:posList>0 0 1E1\n1e1\t20 20</gml:posList>")]
    [InlineData("<gml:pos>0\n0</gml:pos><gml:pos>1E1 10</gml:pos><gml:pos>20 20</gml:pos>")]
    [InlineData("<gml:coordinates>0,0 1E1,10\n20,20</gml:coordinates>")]
    [InlineData("<gml:coordinates>0, 0 1E1 , 10 20,\n20</gml:coordinates>")]
    [InlineData("<gml:coordinates decimal=\",\" cs=\" \" ts=\";\">0,0 0; 10 10,0;20 20</gml:coordinates>")]
    [InlineData("<gml:coord><gml:X>0</gml:X><gml:Y>0</gml:Y></gml:coord><gml:coord><gml:X>10</gml:X><gml:Y>10</gml:Y></gml:coord><gml:coord><gml:X>20</gml:X><gml:Y>20</gml:Y></gml:coord>")]
    [InlineData("<gml:pointProperty><gml:Point><gml:pos>0 0</gml:pos></gml:Point></gml:pointProperty><gml:pos>10 10</gml:pos><gml:pos>20 20</gml:pos>")]
    public async Task PositionsInEveryNotation_AreAllRead(string positions)
        => Assert.Equal(
            [new(0, 0), new(10, 10), new(20, 20)],
            (await ReadShapeAsync($"<gml:LineString>{positions}</gml:LineString>")).Geometry!.Coordinates);

    [Theory]
    [InlineData("<gml:posList>0 0 1 x</gml:posList>")]
    [InlineData("<gml:coordinates>0,0 1</gml:coordinates>")]
    [InlineData("<gml:coord><gml:X>0</gml:X></gml:coord>")]
    public Task PositionThatIsNotNumbers_IsRefused(string positions)
        => Assert.ThrowsAsync<FormatException>(() => ReadShapeAsync($"<gml:LineString>{positions}</gml:LineString>"));

    [Fact]
    public async Task Gml2GeometryAsTheDocument_IsRead()
    {
        var result = await ReadDocumentAsync("""
            <gml:Point xmlns:gml="http://www.opengis.net/gml"><gml:coord><gml:X>1</gml:X><gml:Y>2</gml:Y><gml:Z>3</gml:Z></gml:coord></gml:Point>
            """);

        var position = Assert.Single(result.Features).Geometry!.Coordinate;
        Assert.Equal((1.0, 2.0, 3.0), (position.X, position.Y, position.Z));
    }

    [Fact]
    public Task DocumentNestedTooDeep_IsRefused()
        => Assert.ThrowsAsync<NotSupportedException>(() => ReadShapeAsync(
            string.Concat(Enumerable.Repeat("<gml:MultiGeometry><gml:geometryMember>", 5000)) +
            string.Concat(Enumerable.Repeat("</gml:geometryMember></gml:MultiGeometry>", 5000))));

    [Fact]
    public async Task CurveOfSeveralParts_IsOneLine()
    {
        var line = await ReadShapeAsync($"""
            <gml:CompositeCurve>
              <gml:curveMember><gml:Curve><gml:segments>{Segment("0 0 1 0")}{Segment("1 0 2 0 2 1")}</gml:segments></gml:Curve></gml:curveMember>
              <gml:curveMember><gml:LineString><gml:posList>2 1 5 5</gml:posList></gml:LineString></gml:curveMember>
            </gml:CompositeCurve>
            """);

        Assert.Equal([new(0, 0), new(1, 0), new(2, 0), new(2, 1), new(5, 5)], Assert.IsType<LineString>(line.Geometry).Coordinates);
    }

    [Theory]
    [InlineData("+", 0, 1)]
    [InlineData("-", 1, 0)]
    public async Task OrientableCurve_RunsInItsOrientation(string orientation, double first, double last)
    {
        var line = await ReadShapeAsync($"""
            <gml:MultiCurve><gml:curveMember><gml:OrientableCurve orientation="{orientation}"><gml:baseCurve>
              <gml:LineString><gml:posList>0 0 1 0</gml:posList></gml:LineString>
            </gml:baseCurve></gml:OrientableCurve></gml:curveMember></gml:MultiCurve>
            """);

        Assert.Equal([new(first, 0), new(last, 0)], line.Geometry!.Coordinates);
    }

    [Fact]
    public async Task OrientableSurface_IsReadAsItsBaseSurface()
    {
        var surface = await ReadShapeAsync("""
            <gml:MultiSurface><gml:surfaceMember><gml:OrientableSurface orientation="-"><gml:baseSurface>
              <gml:Polygon><gml:exterior><gml:LinearRing><gml:posList>0 0 1 0 1 1 0 0</gml:posList></gml:LinearRing></gml:exterior></gml:Polygon>
            </gml:baseSurface></gml:OrientableSurface></gml:surfaceMember></gml:MultiSurface>
            """);

        Assert.Equal(0.5, surface.Geometry!.Area);
    }

    [Fact]
    public async Task ShellOfSeveralSurfaces_KeepsEverySurface()
    {
        const string triangle = "<gml:surfaceMember><gml:Polygon><gml:exterior><gml:LinearRing><gml:posList>0 0 1 0 1 1 0 0</gml:posList></gml:LinearRing></gml:exterior></gml:Polygon></gml:surfaceMember>";

        var shell = await ReadShapeAsync($"<gml:Shell>{triangle}{triangle}</gml:Shell>");

        Assert.Equal(2, Assert.IsType<MultiPolygon>(shell.Geometry).Count);
    }

    [Fact]
    public async Task RingOfSeveralCurves_KeepsEveryCurve()
    {
        var ring = await ReadShapeAsync("""
            <gml:Ring>
              <gml:curveMember><gml:LineString><gml:posList>0 0 1 0 1 1</gml:posList></gml:LineString></gml:curveMember>
              <gml:curveMember><gml:LineString><gml:posList>1 1 0 0</gml:posList></gml:LineString></gml:curveMember>
            </gml:Ring>
            """);

        Assert.Equal([new(0, 0), new(1, 0), new(1, 1), new(0, 0)], ring.Geometry!.Coordinates);
    }

    [Fact]
    public Task PolygonWithTwoExteriors_IsRefused()
    {
        const string exterior = "<gml:exterior><gml:LinearRing><gml:posList>0 0 1 0 1 1 0 0</gml:posList></gml:LinearRing></gml:exterior>";

        return Assert.ThrowsAsync<FormatException>(() => ReadShapeAsync($"<gml:Polygon>{exterior}{exterior}</gml:Polygon>"));
    }

    [Fact]
    public Task CurveWithAGapBetweenItsSegments_IsRefused()
        => Assert.ThrowsAsync<FormatException>(
            () => ReadShapeAsync($"<gml:Curve><gml:segments>{Segment("0 0 1 0")}{Segment("3 0 4 0")}</gml:segments></gml:Curve>"));

    [Fact]
    public async Task PluralMemberElement_KeepsEveryMember()
    {
        var points = await ReadShapeAsync("""
            <gml:MultiGeometry><gml:geometryMembers>
              <gml:Point><gml:pos>1 2</gml:pos></gml:Point><gml:Point><gml:pos>3 4</gml:pos></gml:Point>
            </gml:geometryMembers></gml:MultiGeometry>
            """);

        Assert.Equal([new(1, 2), new(3, 4)], points.Geometry!.Coordinates);
    }

    private static string Segment(string positions) => $"<gml:LineStringSegment><gml:posList>{positions}</gml:posList></gml:LineStringSegment>";

    [Fact]
    public async Task ExtentOfTheFirstFeature_IsNotTheExtentOfTheCollection()
    {
        var result = await ReadAsync("""
            <wfs:member><app:Park gml:id="1"><gml:boundedBy><gml:Envelope srsName="EPSG:3857">
              <gml:lowerCorner>0 0</gml:lowerCorner><gml:upperCorner>1 1</gml:upperCorner>
            </gml:Envelope></gml:boundedBy></app:Park></wfs:member>
            <wfs:member><app:Park gml:id="2"/></wfs:member>
            """);

        Assert.Null(result.Extent);
    }

    [Fact]
    public async Task ExtentAcrossTheAntimeridian_StaysNarrow()
    {
        var result = await ReadAsync($"""
            <gml:boundedBy><gml:Envelope srsName="{LatitudeFirst}"><gml:lowerCorner>-20 177</gml:lowerCorner><gml:upperCorner>-16 -178</gml:upperCorner></gml:Envelope></gml:boundedBy>
            <wfs:member><app:Park gml:id="1"/></wfs:member>
            """);

        Assert.Equal(new Envelope(177, 182, -20, -16), result.Extent);
    }

    [Fact]
    public async Task ColumnThatHoldsTextInOneFeature_IsTextInAll()
    {
        var result = await ReadAsync(
            """
            <wfs:member><app:Park gml:id="1"><app:lot>12A</app:lot><app:area>5</app:area></app:Park></wfs:member>
            <wfs:member><app:Park gml:id="2"><app:lot>123</app:lot><app:area/></app:Park></wfs:member>
            <wfs:member><app:Park gml:id="3"><app:lot>007</app:lot><app:area>7.5</app:area></app:Park></wfs:member>
            <wfs:member><app:Tree gml:id="4"><app:lot>9</app:lot></app:Tree></wfs:member>
            """,
            options: new VectorPayloadReadOptions { Query = new VectorPayloadQuery { Where = "lot = '123'" } });
        var all = await ReadAsync("""
            <wfs:member><app:Park gml:id="1"><app:lot>12A</app:lot><app:area>5</app:area></app:Park></wfs:member>
            <wfs:member><app:Park gml:id="2"><app:lot>123</app:lot><app:area/></app:Park></wfs:member>
            <wfs:member><app:Tree gml:id="3"><app:lot>9</app:lot></app:Tree></wfs:member>
            """);

        Assert.Equal("2", Assert.Single(result.Features).Id);
        Assert.Equal(["\"12A\"", "\"123\"", "\"9\""], all.Features.Select(feature => feature.Attributes["lot"].GetRawText()));
        Assert.Equal(JsonValueKind.Number, all.Features[0].Attributes["area"].ValueKind);
    }

    [Fact]
    public async Task ExtentOfAWrappedCollection_IsRead()
    {
        var result = await ReadDocumentAsync("""
            <app:Answer xmlns:app="http://example.com/app" xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:gml="http://www.opengis.net/gml/3.2">
              <wfs:FeatureCollection>
                <gml:boundedBy><gml:Envelope srsName="EPSG:3857"><gml:lowerCorner>0 0</gml:lowerCorner><gml:upperCorner>1 1</gml:upperCorner></gml:Envelope></gml:boundedBy>
                <wfs:member><app:Park gml:id="1"/></wfs:member>
              </wfs:FeatureCollection>
            </app:Answer>
            """);

        Assert.Equal(new Envelope(0, 1, 0, 1), result.Extent);
    }

    [Fact]
    public async Task ExtentOfAFeature_IsNotTheExtentOfACollectionInIt()
    {
        var result = await ReadDocumentAsync("""
            <app:Park gml:id="1" xmlns:app="http://example.com/app" xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:gml="http://www.opengis.net/gml/3.2">
              <gml:boundedBy><gml:Envelope srsName="EPSG:3857"><gml:lowerCorner>0 0</gml:lowerCorner><gml:upperCorner>10 10</gml:upperCorner></gml:Envelope></gml:boundedBy>
              <app:trees><wfs:FeatureCollection>
                <gml:boundedBy><gml:Envelope srsName="EPSG:3857"><gml:lowerCorner>1 1</gml:lowerCorner><gml:upperCorner>2 2</gml:upperCorner></gml:Envelope></gml:boundedBy>
              </wfs:FeatureCollection></app:trees>
            </app:Park>
            """);

        Assert.Equal(new Envelope(0, 10, 0, 10), result.Extent);
    }

    [Fact]
    public async Task NestedPropertyThatHoldsTextInOneFeature_IsTextInAll()
    {
        var result = await ReadAsync("""
            <wfs:member><app:Park gml:id="1"><app:address><app:unit>12A</app:unit><app:floor>1</app:floor><gml:Point srsName="EPSG:3857"><gml:pos>0 0</gml:pos></gml:Point></app:address></app:Park></wfs:member>
            <wfs:member><app:Park gml:id="2"><app:address><app:unit>12</app:unit><app:floor>2</app:floor></app:address></app:Park></wfs:member>
            """);

        Assert.Equal("""{"unit":"12","floor":2}""", result.Features[1].Attributes["address"].GetRawText());
    }

    private static async Task<VectorPayloadFeature> ReadShapeAsync(string geometryXml)
        => Assert.Single((await ReadAsync(
            $"<wfs:member><app:Park gml:id=\"1\"><app:shape>{geometryXml}</app:shape></app:Park></wfs:member>")).Features);

    private static Task<VectorPayloadFeatureSet> ReadAsync(
        string content, string counts = "", VectorPayloadReadOptions? options = null)
        => ReadDocumentAsync(
            $"""
            <wfs:FeatureCollection xmlns:wfs="http://www.opengis.net/wfs/2.0" xmlns:gml="http://www.opengis.net/gml/3.2" xmlns:app="urn:app" {counts}>{content}</wfs:FeatureCollection>
            """,
            options);

    private static async Task<VectorPayloadFeatureSet> ReadDocumentAsync(string xml, VectorPayloadReadOptions? options = null)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        return await VectorPayloadReaders.ReadAsync(stream, VectorPayloadFormat.Gml, options);
    }
}
