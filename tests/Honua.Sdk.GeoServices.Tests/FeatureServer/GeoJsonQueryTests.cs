// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.GeoServices.FeatureServer.Models;
using Honua.Sdk.GeoServices.Tests.Fixtures;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class GeoJsonQueryTests
{
    private static readonly FeatureServerQueryParams GeoJsonQuery = new() { Where = "1=1", Format = FeatureServerFormat.GeoJson };

    [Theory]
    [InlineData("\"exceededTransferLimit\": true")]
    [InlineData("\"properties\": { \"exceededTransferLimit\": true }")]
    public async Task QueryPagesAsync_GeoJson_ReadsEveryPageWithIdsAttributesAndGeometry(string moreRows)
    {
        var client = TestHelpers.CreateFeatureServerClient(request => Task.FromResult(TestHelpers.CreateRawJsonResponse(
            request.RequestUri!.Query.Contains("resultOffset=1", StringComparison.Ordinal)
                ? """{ "type": "FeatureCollection", "features": [{ "type": "Feature", "id": 2, "properties": null, "geometry": null }] }"""
                : $$"""
                  { "type": "FeatureCollection", {{moreRows}}, "features": [
                      { "type": "Feature", "id": 1, "properties": { "name": "Oak" }, "geometry": { "type": "Point", "coordinates": [1, 2] } }] }
                  """)));

        var features = await client.QueryPagesAsync("parks", 0, GeoJsonQuery).SelectMany(page => page.Features!).ToListAsync();

        Assert.Equal(["1", "2"], features.Select(feature => feature.Id));
        Assert.Equal("Oak", features[0].Attributes!["name"].GetString());
        Assert.Equal("Point", features[0].Geometry!.Value.GetProperty("type").GetString());
        Assert.Null(features[1].Geometry);
    }

    [Fact]
    public async Task QueryPagesAsync_DistinctGeoJsonRowsWithoutTheirOwnIds_AreAllReturned()
    {
        var client = TestHelpers.CreateFeatureServerClient(_ => Task.FromResult(TestHelpers.CreateRawJsonResponse(
            """{ "features": [{ "id": 0, "properties": { "kind": "oak" } }, { "id": 0, "properties": { "kind": "elm" } }] }""")));

        var rows = await client.QueryPagesAsync("parks", 0, GeoJsonQuery with { ReturnDistinctValues = true })
            .SelectMany(page => page.Features!).ToListAsync();

        Assert.Equal(["oak", "elm"], rows.Select(row => row.Attributes!["kind"].GetString()));
    }

    [Fact]
    public async Task CountIdsAndExtent_WithAGeoJsonQuery_AskForJson()
    {
        var client = TestHelpers.CreateFeatureServerClient(request =>
        {
            Assert.Contains("f=json", request.RequestUri!.Query, StringComparison.Ordinal);
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(
                """{ "count": 1, "objectIds": [7], "extent": { "xmin": 0, "ymin": 0, "xmax": 1, "ymax": 1 } }"""));
        });

        Assert.Equal(1, await client.QueryCountAsync("parks", 0, GeoJsonQuery));
        Assert.Equal([7L], await client.QueryIdsAsync("parks", 0, GeoJsonQuery));
        Assert.Equal(1, (await client.QueryExtentAsync("parks", 0, GeoJsonQuery)).Xmax);
        Assert.Equal(1, (await client.QueryAsync("parks", 0, GeoJsonQuery with { ReturnCountOnly = true })).Count);
        Assert.Equal([7L], (await client.QueryAsync("parks", 0, GeoJsonQuery with { ReturnIdsOnly = true })).ObjectIds);
        Assert.Equal(1, (await client.QueryAsync("parks", 0, GeoJsonQuery with { ReturnExtentOnly = true })).Extent!.Xmax);
    }
}
