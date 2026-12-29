// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Web;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.FeatureServer.Exceptions;
using Honua.Sdk.GeoServices.Tests.Fixtures;

namespace Honua.Sdk.GeoServices.Tests.FeatureServer;

public sealed class TextObjectIdTests
{
    private static readonly FeatureQueryRequest Query = new() { Source = new FeatureSource { ServiceId = "svc", LayerId = 0 } };

    [Fact]
    public async Task Pages_WithTextObjectIds_AreReadToTheEnd()
    {
        using var http = Serving(offset => offset switch
        {
            0 => Page("\"a\",\"b\"", hasMore: "true"),
            2 => Page("\"c\"", hasMore: "false"),
            _ => TestHelpers.EmptyFeaturePage,
        });

        var pages = await new HonuaFeatureServerClient(http).QueryPagesAsync(Query).ToArrayAsync();

        Assert.Equal(["a", "b", "c"], pages.SelectMany(static page => page.Features).Select(static feature => feature.Id));
    }

    [Fact]
    public async Task Pages_ThatRepeatATextObjectId_Throw()
    {
        using var http = Serving(_ => Page("\"a\"", hasMore: "true"));

        await Assert.ThrowsAsync<HonuaFeatureServerException>(
            async () => await new HonuaFeatureServerClient(http).QueryPagesAsync(Query).CountAsync());
    }

    [Fact]
    public async Task ObjectIds_WrittenAsText_AreRead()
    {
        using var http = Serving(_ => """{"objectIdFieldName":"id","objectIds":["7","8"]}""");

        var result = await new HonuaFeatureServerClient(http).QueryAsync(Query with { ReturnIdsOnly = true });

        Assert.Equal([7, 8], result.ObjectIds);
    }

    [Fact]
    public async Task ObjectIdsOfAWindow_WrittenAsText_AreRead()
    {
        using var http = Serving(_ => Page("\"7\",\"8\"", hasMore: "false"));

        var result = await new HonuaFeatureServerClient(http).QueryAsync(Query with { ReturnIdsOnly = true, Limit = 2 });

        Assert.Equal([7, 8], result.ObjectIds);
    }

    private static string Page(string ids, string hasMore)
    {
        var features = string.Join(',', ids.Split(',').Select(static id => $$$"""{"attributes":{"id":{{{id}}}}}"""));
        return $$"""{"objectIdFieldName":"id","features":[{{features}}],"exceededTransferLimit":{{hasMore}}}""";
    }

    private static HttpClient Serving(Func<int, string> pageAt) => new(new MockHttpHandler(request =>
    {
        var offset = HttpUtility.ParseQueryString(request.RequestUri!.Query)["resultOffset"] ?? "0";
        return Task.FromResult(TestHelpers.CreateRawJsonResponse(pageAt(int.Parse(offset))));
    }))
    {
        BaseAddress = new Uri("https://honua.test"),
    };
}
