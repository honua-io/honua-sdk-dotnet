// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Web;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Tests.Fixtures;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class FeatureServerEditGeometryTests
{
    public static TheoryData<string, string> SentGeometries => new()
    {
        { """{"type":"Point","coordinates":[-157.8,21.3]}""", """{"x":-157.8,"y":21.3,"spatialReference":{"wkid":4326,"latestWkid":4326}}""" },
        { """{"type":"LineString","coordinates":[[0,1],[2,3]]}""", """{"paths":[[[0,1],[2,3]]],"spatialReference":{"wkid":4326,"latestWkid":4326}}""" },
        { """{"type":"Polygon","coordinates":[[[0,0],[0,1],[1,1],[0,0]]]}""", """{"rings":[[[0,0],[0,1],[1,1],[0,0]]],"spatialReference":{"wkid":4326,"latestWkid":4326}}""" },
        { """{"x":500000,"y":2355000,"spatialReference":{"wkid":32604}}""", """{"x":500000,"y":2355000,"spatialReference":{"wkid":32604}}""" },
        { """{"curvePaths":[[[0,0],{"c":[[3,3],[1,4]]}]]}""", """{"curvePaths":[[[0,0],{"c":[[3,3],[1,4]]}]]}""" },
    };

    [Theory]
    [MemberData(nameof(SentGeometries))]
    public async Task SharedEdits_SendGeoServicesGeometry(string geometry, string expected)
    {
        var sent = new List<(string Kind, JsonElement Geometry)>();
        var feature = new FeatureEditFeature { ObjectId = 7, Geometry = JsonElement.Parse(geometry) };

        await RecordingClient(sent).ApplyEditsAsync(new FeatureEditRequest { Source = Source, Adds = [feature], Updates = [feature] });

        AssertSent(expected, sent);
    }

    [Theory]
    [MemberData(nameof(SentGeometries))]
    public async Task NativeEdits_SendGeoServicesGeometry(string geometry, string expected)
    {
        var sent = new List<(string Kind, JsonElement Geometry)>();
        var feature = new FeatureServerFeature { Attributes = [], Geometry = JsonElement.Parse(geometry) };

        await RecordingClient(sent).ApplyEditsAsync("svc", 0, new FeatureServerEditRequest { Adds = [feature], Updates = [feature] });

        AssertSent(expected, sent);
    }

    [Theory]
    [InlineData("""{"type":"GeometryCollection","geometries":[{"type":"Point","coordinates":[1,2]}]}""", typeof(NotSupportedException))]
    [InlineData("""{"type":"Point","coordinates":["east","north"]}""", typeof(ArgumentException))]
    [InlineData("""{"type":"Feature","geometry":{"type":"Point","coordinates":[1,2]}}""", typeof(ArgumentException))]
    public async Task GeometryTheServerCannotRead_IsRefusedBeforeAnythingIsSent(string geometry, Type expectedError)
    {
        var sent = new List<(string Kind, JsonElement Geometry)>();

        var error = await Record.ExceptionAsync(() => RecordingClient(sent).ApplyEditsAsync(
            new FeatureEditRequest { Source = Source, Adds = [new FeatureEditFeature { Geometry = JsonElement.Parse(geometry) }] }));

        Assert.IsType(expectedError, error);
        Assert.Empty(sent);
    }

    private static FeatureSource Source => new() { ServiceId = "svc", LayerId = 0 };

    private static void AssertSent(string expected, List<(string Kind, JsonElement Geometry)> sent)
    {
        Assert.Equal(["adds", "updates"], sent.Select(edit => edit.Kind));
        Assert.All(sent, edit => Assert.True(JsonElement.DeepEquals(JsonElement.Parse(expected), edit.Geometry), edit.Geometry.GetRawText()));
    }

    private static HonuaFeatureServerClient RecordingClient(List<(string Kind, JsonElement Geometry)> sent)
        => TestHelpers.CreateFeatureServerClient(async request =>
        {
            if (request.Content is null)
            {
                return TestHelpers.CreateRawJsonResponse("""{"id":0,"objectIdField":"OBJECTID"}""");
            }

            var form = HttpUtility.ParseQueryString(await request.Content.ReadAsStringAsync());
            foreach (var kind in new[] { "adds", "updates" }.Where(kind => form[kind] is not null))
            {
                sent.Add((kind, JsonElement.Parse(form[kind]!)[0].GetProperty("geometry")));
            }

            return TestHelpers.CreateRawJsonResponse(
                """{"addResults":[{"objectId":1,"success":true}],"updateResults":[{"objectId":7,"success":true}]}""");
        });
}
