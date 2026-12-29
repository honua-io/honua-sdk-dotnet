// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Security;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Geometry.Vector;

namespace Honua.Sdk.Geometry.Tests.Vector;

public sealed class VectorReaderCrsNameTests
{
    public static TheoryData<string> Spellings() => new(CrsSpellingTable.Spellings.Keys);

    [Theory]
    [MemberData(nameof(Spellings))]
    public async Task GmlReader_AppliesTheAxisOrderOfEverySpelling(string spelling)
    {
        var gml = $"""
            <gml:Point xmlns:gml="http://www.opengis.net/gml/3.2" srsName="{SecurityElement.Escape(spelling)}"><gml:pos>1 2</gml:pos></gml:Point>
            """;
        if (CrsSpellingTable.Spellings[spelling] is not { } expected)
        {
            var refusal = await Assert.ThrowsAsync<FormatException>(() => ReadGeometryAsync(gml, VectorPayloadFormat.Gml));
            Assert.Contains(spelling, refusal.Message);
            return;
        }

        var geometry = await ReadGeometryAsync(gml, VectorPayloadFormat.Gml);
        Assert.Equal(expected.EpsgCode, geometry.SRID);
        Assert.Equal(expected.LatitudeFirst ? (2, 1) : (1, 2), (geometry.Coordinate.X, geometry.Coordinate.Y));
    }

    [Theory]
    [MemberData(nameof(Spellings))]
    public async Task GeoJsonReader_ReadsTheCrsOfEverySpelling(string spelling)
    {
        var json = $$"""
            {
              "type": "Feature",
              "crs": { "type": "name", "properties": { "name": {{JsonSerializer.Serialize(spelling)}} } },
              "properties": {},
              "geometry": { "type": "Point", "coordinates": [1, 2] }
            }
            """;
        if (CrsSpellingTable.Spellings[spelling] is not { } expected)
        {
            var refusal = await Assert.ThrowsAsync<FormatException>(() => ReadGeometryAsync(json, VectorPayloadFormat.GeoJson));
            Assert.Contains(spelling, refusal.Message);
            return;
        }

        var geometry = await ReadGeometryAsync(json, VectorPayloadFormat.GeoJson);
        Assert.Equal(expected.EpsgCode, geometry.SRID);
        Assert.Equal((1, 2), (geometry.Coordinate.X, geometry.Coordinate.Y));
    }

    private static async Task<NetTopologySuite.Geometries.Geometry> ReadGeometryAsync(string payload, VectorPayloadFormat format)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(payload));
        var result = await VectorPayloadReaders.ReadAsync(stream, format);
        return Assert.Single(result.Features).Geometry!;
    }
}
