// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Geometry.Vector;
using NetTopologySuite.Geometries;

namespace Honua.Sdk.Geometry.Tests.Vector;

public sealed class GeoServicesJsonSetTests
{
    [Theory]
    [InlineData("""  "hasM":true, """, "", double.NaN, 200)]
    [InlineData("""  "hasZ":true, """, "", 200, double.NaN)]
    [InlineData("""  "hasZ":true, """, """, "hasM":true, "hasZ":false """, double.NaN, 200)]
    public void ThirdOrdinate_IsWhatTheSetStates_UnlessTheGeometryDoes(string set, string geometry, double z, double m)
    {
        var line = Read($$"""{ {{set}} "features":[{"attributes":{},"geometry":{"paths":[[[0,0,100],[10,0,200]]]{{geometry}} } }]}""")
            .Features[0].Geometry!.Coordinates[1];

        Assert.Equal((z, m), (line.Z, line.M));
    }

    [Fact]
    public void ObjectIdThatIsNotAnInteger_IsRefused()
        => Assert.Contains("\"a\"", Assert.Throws<JsonException>(() => Read("""{"features":[],"objectIds":["a",2]}""")).Message, StringComparison.Ordinal);

    [Fact]
    public void ErrorDocument_IsNotAnEmptyLayer()
    {
        var error = Assert.Throws<JsonException>(() => Read("""{"error":{"code":498,"message":"Invalid token."}}"""));

        Assert.Contains("Invalid token.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ExtentOfAnEmptyLayer_IsAbsent()
        => Assert.Null(Read("""{"features":[],"count":"many","extent":{"xmin":"NaN","ymin":"NaN","xmax":"NaN","ymax":"NaN"}}""").Extent);

    [Fact]
    public void ExtentAcrossTheAntimeridian_StaysNarrow()
        => Assert.Equal(new Envelope(177, 182, -20, -16), Read("""{"features":[],"extent":{"xmin":177,"ymin":-20,"xmax":-178,"ymax":-16}}""").Extent);

    [Theory]
    [InlineData(4326, 177, 182, "178,-179")]
    [InlineData(4326, -183, -178, "178,-179")]
    [InlineData(4326, 170, 180, "178")]
    [InlineData(3857, 177, 182, "178")]
    public void Bounds_PastTheAntimeridian_FindBothSidesInDegrees(int wkid, double west, double east, string expected)
    {
        var json = $$$"""
            {"spatialReference":{"wkid":{{{wkid}}}},"features":[
              {"attributes":{"x":178},"geometry":{"x":178,"y":0}},
              {"attributes":{"x":-179},"geometry":{"x":-179,"y":0}},
              {"attributes":{"x":0},"geometry":{"x":0,"y":0}}]}
            """;

        var rows = new GeoServicesJsonVectorPayloadReader().Read(
            JsonElement.Parse(json), new VectorPayloadReadOptions { Query = new() { Bounds = new Envelope(west, east, -1, 1) } });

        Assert.Equal(expected, string.Join(',', rows.Features.Select(feature => feature.Attributes["x"])));
    }

    private static VectorPayloadFeatureSet Read(string json) => new GeoServicesJsonVectorPayloadReader().Read(JsonElement.Parse(json));
}
