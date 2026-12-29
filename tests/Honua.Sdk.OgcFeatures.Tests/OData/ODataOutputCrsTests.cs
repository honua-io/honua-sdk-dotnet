// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.OData.Models;

namespace Honua.Sdk.OgcFeatures.Tests.OData;

public sealed class ODataOutputCrsTests
{
    private const string Zone4 = """{"type":"Point","coordinates":[1,2],"crs":{"type":"name","properties":{"name":"EPSG:26904"}}}""";
    private const string Mercator = """{"type":"Point","coordinates":[1,2],"crs":{"type":"name","properties":{"name":"urn:ogc:def:crs:EPSG::3857"}}}""";
    private const string Unnamed = """{"type":"Point","coordinates":[1,2]}""";
    private static readonly ODataEntityKey Key = ODataEntityKey.ForFeature(1, 2);

    [Theory]
    [InlineData(Zone4, Zone4, "EPSG:26904")]
    [InlineData(Mercator, "null", "EPSG:3857")]
    [InlineData(Zone4, Mercator, null)]
    [InlineData(Zone4, Unnamed, null)]
    [InlineData("null", "null", null)]
    public async Task Pages_StateTheCrsThatTheirGeometryNames(string first, string second, string? crs)
    {
        await WithReplyAsync(Page(first, second), async client =>
        {
            Assert.Equal(crs, (await client.QueryEntitiesAsync("Features")).Crs);
            Assert.Equal(crs, (await client.QueryPagesAsync("Features").SingleAsync()).Crs);
            Assert.Equal(crs, (await client.GetDeltaAsync("Features")).Crs);
        });
        await WithReplyAsync(Entity(Zone4), async client => Assert.Equal("EPSG:26904", (await client.GetEntityAsync(Key)).Crs));
    }

    private static readonly Uri NextPage = new("/odata/Features?$skiptoken=2", UriKind.Relative);

    [Theory]
    [InlineData("EPSG:26904")]
    [InlineData("urn:ogc:def:crs:EPSG::26904")]
    [InlineData("http://www.opengis.net/def/crs/EPSG/0/26904")]
    public async Task OutputCrs_ServerReturnsIt_ReturnsTheRows(string requested)
    {
        var query = new ODataQueryOptions { OutputCrs = requested };
        await WithReplyAsync(Page(Zone4, "null"), async client =>
        {
            Assert.Equal(2, (await client.QueryEntitiesAsync("Features", query)).Entities.Count);
            Assert.Equal(2, (await client.QueryNextPageAsync(NextPage, query)).Entities.Count);
            Assert.Equal(2, (await client.QueryPagesAsync("Features", query).SingleAsync()).Entities.Count);
            Assert.Equal(2, (await client.GetDeltaAsync("Features", query)).Entities.Count);
            Assert.Equal(2, (await client.GetDeltaByLinkAsync(NextPage, query)).Entities.Count);
        });
        await WithReplyAsync(Entity(Zone4), async client => Assert.NotNull((await client.GetEntityAsync(Key, query)).Entity));
    }

    [Theory]
    [InlineData(Zone4, "EPSG:26904")]
    [InlineData(Unnamed, "does not name")]
    public async Task OutputCrs_ServerReturnsAnother_Throws(string geometry, string named)
    {
        var query = new ODataQueryOptions { OutputCrs = "EPSG:3857" };
        await WithReplyAsync(Page(Mercator, geometry), async client =>
        {
            await AssertRefusedAsync(() => client.QueryEntitiesAsync("Features", query));
            await AssertRefusedAsync(() => client.QueryNextPageAsync(NextPage, query));
            await AssertRefusedAsync(() => client.QueryPagesAsync("Features", query).CountAsync().AsTask());
            await AssertRefusedAsync(() => client.GetDeltaAsync("Features", query));
            await AssertRefusedAsync(() => client.GetDeltaByLinkAsync(NextPage, query));
        });
        await WithReplyAsync(Entity(geometry), client => AssertRefusedAsync(() => client.GetEntityAsync(Key, query)));

        async Task AssertRefusedAsync(Func<Task> read)
        {
            var error = await Assert.ThrowsAsync<HonuaODataException>(read);
            Assert.Contains(named, error.Message, StringComparison.Ordinal);
            Assert.Contains("EPSG:3857", error.Message, StringComparison.Ordinal);
        }
    }

    private static string Entity(string geometry) => $$"""{"ObjectId":1,"Geometry":{{geometry}},"note":{"type":"text"} }""";

    private static string Page(string first, string second) => $$"""{"value":[{{Entity(first)}},{{Entity(second)}}] }""";

    private static async Task WithReplyAsync(string body, Func<HonuaODataClient, Task> read)
    {
        using var handler = new MockHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        }));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        await read(new HonuaODataClient(http));
    }
}
