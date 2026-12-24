// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using Honua.Sdk.Catalogs.Stac;
using Honua.Sdk.Catalogs.Stac.Models;
using Honua.Sdk.Catalogs.StacTests.Fixtures;

namespace Honua.Sdk.Catalogs.StacTests;

public sealed class StacSortByTests
{
    private const string NoItems = """{"type":"FeatureCollection","features":[]}""";
    private static readonly JsonElement Area = JsonElement.Parse("""{"type":"Point","coordinates":[-157.8,21.3]}""");

    public static TheoryData<Func<HonuaStacClient, Task>> SortedSearches =>
    [
        client => client.SearchAsync(new StacSearchQuery { Intersects = Area, SortBy = "-datetime,+id,title" }),
        client => client.SearchJsonAsync(new StacSearchQuery { Intersects = Area, SortBy = "-datetime,+id,title" }),
        client => client.PostSearchAsync(new StacSearchRequest { SortBy = "-datetime, id,title" }),
        client => client.PostSearchPagesAsync(new StacSearchRequest { SortBy = "-datetime, id,title" }).ToListAsync().AsTask(),
    ];

    [Theory]
    [MemberData(nameof(SortedSearches))]
    public async Task PostedSearch_SendsEachSortFieldWithItsDirection(Func<HonuaStacClient, Task> search)
    {
        string? body = null;
        var client = TestHelpers.CreateStacClient(async request =>
        {
            body = await request.Content!.ReadAsStringAsync();
            return TestHelpers.CreateRawJsonResponse(NoItems);
        });

        await search(client);

        using var sent = JsonDocument.Parse(body!);
        Assert.Equal(
            """[{"field":"datetime","direction":"desc"},{"field":"id","direction":"asc"},{"field":"title","direction":"asc"}]""",
            sent.RootElement.GetProperty("sortby").GetRawText());
    }

    [Fact]
    public void SortBy_ReadsBackWhatItWrote()
    {
        var request = new StacSearchRequest { SortBy = "-datetime,id" };

        var read = JsonSerializer.Deserialize<StacSearchRequest>(JsonSerializer.Serialize(request));

        Assert.Equal(request.SortBy, read!.SortBy);
    }
}
