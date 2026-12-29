// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Catalogs.Stac.Models;
using Honua.Sdk.Catalogs.StacTests.Fixtures;
using Honua.Sdk.Testing;

namespace Honua.Sdk.Catalogs.StacTests;

public sealed class StacPagingTests
{
    [Fact]
    public async Task PostSearchPagesAsync_NextLinksDifferByHeaderOnly_ReturnsEveryPage()
    {
        var client = TestHelpers.CreateStacClient(request =>
        {
            var page = request.Headers.TryGetValues("Search-After", out var after) ? int.Parse(after.Single(), CultureInfo.InvariantCulture) + 1 : 1;
            var links = page == 3
                ? ""
                : $$"""{ "href": "https://honua.example.test/stac/search", "rel": "next", "method": "POST", "headers": { "Search-After": "{{page}}" } }""";
            return Task.FromResult(TestHelpers.CreateRawJsonResponse(
                $$"""{ "type": "FeatureCollection", "features": [{ "type": "Feature", "id": "scene-{{page}}" }], "links": [{{links}}] }"""));
        });

        var ids = await client.PostSearchPagesAsync(new StacSearchRequest { Limit = 1 })
            .Take(10).SelectMany(page => page.Features!).Select(item => item.Id).ToListAsync();

        Assert.Equal(["scene-1", "scene-2", "scene-3"], ids);
    }

    [Fact]
    public async Task PagesFromAnOffset_LeftoverLinkAfterTheLastRow_Completes()
    {
        var client = TestHelpers.CreateStacClient(request => Task.FromResult(TestHelpers.CreateRawJsonResponse($$"""
            {
                "type": "FeatureCollection", "numberMatched": 11, "features": [{ "type": "Feature", "id": "scene-11" }],
                "links": [{ "href": "{{request.RequestUri}}", "rel": "next", "method": "{{request.Method}}" }]
            }
            """)));

        Assert.Equal(1, await client.GetItemsPagesAsync("scenes", new StacItemsQuery { Offset = 10 }).CountAsync());
        Assert.Equal(1, await client.SearchPagesAsync(new StacSearchQuery { Offset = 10 }).CountAsync());
        Assert.Equal(1, await client.PostSearchPagesAsync(new StacSearchRequest { Offset = 10 }).CountAsync());
    }
}
