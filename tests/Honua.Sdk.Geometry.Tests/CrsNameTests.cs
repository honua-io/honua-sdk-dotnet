// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Geometry.Tests;

public sealed class CrsNameTests
{
    public static TheoryData<string> Spellings() => new(CrsSpellingTable.Spellings.Keys);

    [Fact]
    public void Table_HoldsAtLeastFortySpellings()
        => Assert.True(CrsSpellingTable.Spellings.Count >= 40);

    [Theory]
    [MemberData(nameof(Spellings))]
    public void Parse_GivesTheSameCrsForEverySpelling(string spelling)
    {
        var expected = CrsSpellingTable.Spellings[spelling];
        Assert.Equal(expected is not null, HonuaSpatialReference.TryParse(spelling, out var parsed));
        if (expected is null)
        {
            Assert.Contains(spelling, Assert.Throws<FormatException>(() => HonuaSpatialReference.Parse(spelling)).Message);
            return;
        }

        Assert.Equal(expected.EpsgCode, parsed!.LatestWkid);
        Assert.Equal($"EPSG:{expected.EpsgCode}", parsed.Identifier);
        Assert.True(parsed.IsEquivalentTo(HonuaSpatialReference.FromWkid(expected.EpsgCode)));
    }

    [Fact]
    public void Parse_ReadsVerticalCodesAndOtherAuthorities()
    {
        var compound = HonuaSpatialReference.Parse("EPSG:4326+5773");
        Assert.Equal((4326, 5773), (compound.Wkid, compound.VcsWkid));
        Assert.Equal("EPSG:4326+5773", compound.Identifier);
        Assert.Equal(105700, HonuaSpatialReference.Parse("EPSG:4326+105700").VcsWkid);

        Assert.Equal("ESRI:102008", HonuaSpatialReference.Parse("102008").Identifier);
        Assert.Equal(102008, HonuaSpatialReference.Parse("ESRI:102008").Wkid);
        Assert.Null(HonuaSpatialReference.Parse("http://www.opengis.net/def/crs/IAU/2015/49900").Wkid);
    }

    [Theory]
    [InlineData("urn:ogc:def:crs,crs:EPSG::3006,crs:EPSG::5613", "EPSG:3006+5613")]
    [InlineData("urn:ogc:def:crs,crs:OGC:1.3:CRS84,crs:EPSG::5773", "EPSG:4326+5773")]
    [InlineData("http://www.opengis.net/def/crs-compound?2=http%3A%2F%2Fwww.opengis.net%2Fdef%2Fcrs%2FEPSG%2F0%2F5773&1=http%3A%2F%2Fwww.opengis.net%2Fdef%2Fcrs%2FEPSG%2F0%2F4326", "EPSG:4326+5773")]
    public void Parse_ReadsCompoundUrnsAndUris(string name, string identifier)
        => Assert.Equal(identifier, HonuaSpatialReference.Parse(name).Identifier);

    [Theory]
    [InlineData("urn:ogc:def:crs,crs:EPSG::4326")]
    [InlineData("urn:ogc:def:crs,crs:EPSG::4326,crs:EPSG::5773,crs:EPSG::9999")]
    [InlineData("urn:ogc:def:crs,crs:EPSG::4326,cs:EPSG::6500")]
    [InlineData("urn:ogc:def:crs,crs:EPSG::4326,crs:EPSG::3857")]
    [InlineData("urn:ogc:def:crs,crs:EPSG::5773,crs:EPSG::4326")]
    [InlineData("http://www.opengis.net/def/crs-compound?1=http://www.opengis.net/def/crs/EPSG/0/4326&2=http://www.opengis.net/def/crs/EPSG/0/32604")]
    [InlineData("EPSG:4326+3857")]
    [InlineData("EPSG:4326+EPSG:26904")]
    [InlineData("urn:ogc:def:crs,crs:EPSG::4326,crs:LOCAL::7")]
    [InlineData("urn:ogc:def:crs,crs:EPSG::4326,crs:OGC:1.3:CRS84")]
    [InlineData("http://www.opengis.net/def/crs-compound?1=http://www.opengis.net/def/crs/EPSG/0/4326&1=http://www.opengis.net/def/crs/EPSG/0/5773")]
    [InlineData("http://www.opengis.net/def/crs-compound?1=http://www.opengis.net/def/crs/EPSG/0/4326&2=http://www.opengis.net/def/crs/EPSG/0/5773&3")]
    [InlineData("http://www.opengis.net/def/crs-compound?1=http://www.opengis.net/def/crs/EPSG/0/4326")]
    public void Parse_CompoundNameItCannotRead_SaysWhichFormIsRead(string name)
    {
        var refusal = Assert.Throws<FormatException>(() => HonuaSpatialReference.Parse(name));

        Assert.Contains(name, refusal.Message, StringComparison.Ordinal);
        Assert.Contains("compound", refusal.Message, StringComparison.Ordinal);
        Assert.Contains("vertical", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("CRS84h", 4979)]
    [InlineData("OGC:CRS83", 4269)]
    [InlineData("urn:ogc:def:crs:OGC:1.3:CRS27", 4267)]
    public void Parse_ReadsTheOtherOgcLongitudeFirstNames(string name, int code)
        => Assert.Equal(code, HonuaSpatialReference.Parse(name).Wkid);

    [Fact]
    public void IsEquivalentTo_TreatsLatestCodeAsEqual()
    {
        var alias = HonuaSpatialReference.FromWkid(102100, 3857);
        Assert.True(alias.IsEquivalentTo(HonuaSpatialReference.WebMercator));
        Assert.True(HonuaSpatialReference.WebMercator.IsEquivalentTo(alias));
        Assert.True(HonuaSpatialReference.FromWkid(102100).IsEquivalentTo(alias));
        Assert.False(alias.IsEquivalentTo(HonuaSpatialReference.Wgs84));
        Assert.False(alias.IsEquivalentTo(null));
        Assert.True(HonuaSpatialReference.FromAuthorityCode("IAU", 49900)
            .IsEquivalentTo(HonuaSpatialReference.FromAuthorityCode("iau", 49900)));
        Assert.False(HonuaSpatialReference.FromAuthorityCode("IAU", 3857).IsEquivalentTo(alias));
    }

    [Fact]
    public void Transform_ResolvesTheAliasThroughItsLatestCode()
    {
        var point = new NetTopologySuite.Geometries.Point(-157.8, 21.3) { SRID = 4326 };
        var projected = new HonuaCoordinateTransformer().Transform(
            point, HonuaSpatialReference.Wgs84, HonuaSpatialReference.FromWkid(102100, 3857));
        Assert.InRange(projected.Coordinate.X, -17_570_000, -17_560_000);
    }

    [Theory]
    [InlineData(4326, true)]
    [InlineData(4269, true)]
    [InlineData(4258, true)]
    [InlineData(4979, true)]
    [InlineData(4322, true)]
    [InlineData(4167, true)]
    [InlineData(7844, true)]
    [InlineData(4283, true)]
    [InlineData(104905, true)]
    [InlineData(3857, false)]
    [InlineData(26904, false)]
    [InlineData(4978, false)]
    [InlineData(4087, false)]
    [InlineData(102008, false)]
    public void IsGeographic_FollowsTheCrsRegistry(int code, bool expected)
        => Assert.Equal(expected, HonuaSpatialReference.FromWkid(code).IsGeographic);

    [Theory]
    [InlineData("GEOGCS[\"local\",UNIT[\"degree\",0.0174532925199433]]", true)]
    [InlineData("GEOGCRS[\"local\"]", true)]
    [InlineData("COMPD_CS[\"c\",GEOGCS[\"g\"],VERT_CS[\"v\"]]", true)]
    [InlineData("COMPD_CS[\"c\",PROJCS[\"p\",GEOGCS[\"g\"]],VERT_CS[\"v\"]]", false)]
    [InlineData("GEODCRS[\"g\",CS[ellipsoidal,2]]", true)]
    [InlineData("GEODCRS[\"earth centred\",CS[Cartesian,3]]", false)]
    [InlineData("PROJCS[\"p\",GEOGCS[\"g\"]]", false)]
    [InlineData("BOUNDCRS[SOURCECRS[GEOGCRS[\"g\"]],TARGETCRS[GEOGCRS[\"WGS 84\"]]]", true)]
    [InlineData("BOUNDCRS[SOURCECRS[ENGCRS[\"site\"]],TARGETCRS[GEOGCRS[\"WGS 84\"]]]", false)]
    [InlineData("COMPOUNDCRS[\"Geodetic site grid\",ENGCRS[\"site\"],VERTCRS[\"m\"]]", false)]
    [InlineData("BOUNDCRS[SOURCECRS[GEODCRS[\"g\",CS[ellipsoidal,2]]],TARGETCRS[GEODCRS[\"ECEF\",CS[Cartesian,3]]]]", true)]
    [InlineData("BOUNDCRS[SOURCECRS[COMPOUNDCRS[\"c\",GEOGCRS[\"g\"],VERTCRS[\"v\"]]],TARGETCRS[GEOGCRS[\"WGS 84\"]]]", true)]
    [InlineData("LOCAL_CS[\"site grid\"]", false)]
    public void IsGeographic_ReadsWkt(string wkt, bool expected)
        => Assert.Equal(expected, HonuaSpatialReference.Parse(wkt).IsGeographic);
}
