// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Web;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.OgcFeatures.Wfs;

namespace Honua.Sdk.OgcFeatures.WfsTests;

public sealed class LongIdListTests
{
    [Theory]
    [InlineData(null, null, 0, 3000)]
    [InlineData(1500, 700, 700, 1500)]
    public async Task LongIdList_IsReadInPartsThatFitTheAddress(int? limit, int? offset, int skipped, int rowCount)
    {
        var requests = new List<Uri>();
        using var handler = new MockHttpHandler(request =>
        {
            requests.Add(request.RequestUri!);
            var ids = HttpUtility.ParseQueryString(request.RequestUri!.Query)["RESOURCEID"]!.Split(',');
            var features = string.Join(',', ids.Select(id => $$"""{"properties":{},"id":"{{id}}","type":"Feature"}"""));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $$"""{"type":"FeatureCollection","numberMatched":{{ids.Length}},"features":[{{features}}]}""",
                    Encoding.UTF8,
                    "application/geo+json"),
            });
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaWfsClient(http);
        string[] ids = [.. Enumerable.Range(1_000_000, 3000).Select(id => $"parks.{id}")];
        var query = new FeatureQueryRequest
        {
            Source = new FeatureSource { TypeName = "ns:parks" },
            FeatureIds = ids,
            Limit = limit,
            Offset = offset,
        };

        var result = await client.QueryAsync(query);
        var pages = await client.QueryPagesAsync(query).ToArrayAsync();

        var expected = ids.Skip(skipped).Take(rowCount).ToArray();
        Assert.Equal(expected, result.Features.Select(feature => feature.Id));
        Assert.Equal(expected, pages.SelectMany(page => page.Features).Select(feature => feature.Id));
        Assert.Equal(limit is not null, result.HasMoreResults);
        Assert.Equal(limit is not null, pages[^1].HasMoreResults);
        Assert.All(requests, request => Assert.InRange(request.AbsoluteUri.Length, 1, 8000));
        await Assert.ThrowsAsync<NotSupportedException>(() => client.QueryAsync(query with { OrderBy = "name" }));
    }
}
