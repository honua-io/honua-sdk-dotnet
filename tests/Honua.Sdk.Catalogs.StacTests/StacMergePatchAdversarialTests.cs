// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Catalogs.Stac.Models;
using Honua.Sdk.Catalogs.StacTests.Fixtures;

namespace Honua.Sdk.Catalogs.StacTests;

public sealed class StacMergePatchAdversarialTests
{
    [Fact]
    public async Task PostSearchPagesAsync_MergeTrue_AppliesRfc7396RecursiveMergeAndNullDeletion()
    {
        JsonDocument? secondRequestBody = null;
        var call = 0;
        var client = TestHelpers.CreateStacClient(async request =>
        {
            call++;
            if (call == 1)
            {
                return TestHelpers.CreateRawJsonResponse("""
                    {
                      "type": "FeatureCollection",
                      "features": [{ "type": "Feature", "id": "item-1" }],
                      "links": [{
                        "href": "https://honua.example.test/stac/search",
                        "rel": "next",
                        "method": "POST",
                        "merge": true,
                        "body": {
                          "datetime": null,
                          "query": {
                            "eo:cloud_cover": { "lte": 15 },
                            "platform": null
                          }
                        }
                      }]
                    }
                    """);
            }

            secondRequestBody = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
            return TestHelpers.CreateRawJsonResponse("""
                {
                  "type": "FeatureCollection",
                  "features": [{ "type": "Feature", "id": "item-2" }],
                  "links": []
                }
                """);
        });

        var initial = new StacSearchRequest
        {
            Datetime = "2026-01-01/2026-02-01",
            Query = JsonSerializer.Deserialize<JsonElement>("""{"eo:cloud_cover":{"lte":50},"view:sun_elevation":{"gte":30},"platform":"sentinel-2"}"""),
        };

        var pages = await client.PostSearchPagesAsync(initial).ToListAsync();

        Assert.Equal(2, pages.Count);
        Assert.NotNull(secondRequestBody);
        var root = secondRequestBody!.RootElement;
        Assert.False(root.TryGetProperty("datetime", out _), "RFC 7396 merge: null must remove 'datetime'.");

        var query = root.GetProperty("query");
        Assert.Equal(15, query.GetProperty("eo:cloud_cover").GetProperty("lte").GetInt32());
        Assert.True(query.TryGetProperty("view:sun_elevation", out var sun), "RFC 7396 merge must preserve sibling nested object 'view:sun_elevation'.");
        Assert.Equal(30, sun.GetProperty("gte").GetInt32());
        Assert.False(query.TryGetProperty("platform", out _), "RFC 7396 merge: null must remove nested property 'platform'.");
    }
}
