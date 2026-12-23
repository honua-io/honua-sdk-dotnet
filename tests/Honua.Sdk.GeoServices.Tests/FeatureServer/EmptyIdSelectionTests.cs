// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Web;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Models;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class EmptyIdSelectionTests
{
    [Theory]
    [InlineData(true, false, "1=0")]
    [InlineData(false, true, "1=0")]
    [InlineData(true, true, "1=0")]
    [InlineData(false, false, "a=1")]
    public async Task SharedQuery_EmptyIdList_SelectsNoRows(bool hasIds, bool hasFeatureIds, string where)
    {
        var request = new FeatureQueryRequest
        {
            Source = new FeatureSource { ServiceId = "svc", LayerId = 0 },
            Filter = "a=1",
            Ids = hasIds ? [] : null,
            FeatureIds = hasFeatureIds ? [] : null,
        };

        Assert.Equal(where, await SentWhereAsync(client => client.QueryAsync(request)));
        Assert.Equal(where, await SentWhereAsync(async client => await client.QueryPagesAsync(request).CountAsync()));
    }

    [Fact]
    public async Task NativeQuery_EmptyObjectIds_SelectsNoRows()
    {
        var query = new FeatureServerQueryParams { Where = "a=1", ObjectIds = [] };

        Assert.Equal("1=0", await SentWhereAsync(client => client.QueryAsync("svc", 0, query)));
        Assert.Equal("1=0", await SentWhereAsync(client => client.QueryCountAsync("svc", 0, query)));
        Assert.Equal("1=0", await SentWhereAsync(client => client.QueryIdsAsync("svc", 0, query)));
        Assert.Equal("1=0", await SentWhereAsync(client => client.QueryRawAsync("svc", 0, query)));
    }

    private static async Task<string?> SentWhereAsync(Func<HonuaFeatureServerClient, Task> query)
    {
        string? where = null;
        using var handler = new MockHttpHandler(request =>
        {
            where = HttpUtility.ParseQueryString(request.RequestUri!.Query)["where"];
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"count":0,"features":[]}""", Encoding.UTF8, "application/json"),
            });
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        await query(new HonuaFeatureServerClient(http));
        return where;
    }
}
