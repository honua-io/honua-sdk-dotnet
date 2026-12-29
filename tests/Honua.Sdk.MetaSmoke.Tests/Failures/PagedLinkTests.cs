// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Catalogs.Records;
using Honua.Sdk.Catalogs.Stac;
using Honua.Sdk.Catalogs.Stac.Models;
using Honua.Sdk.OgcFeatures;
using Xunit;

namespace Honua.Sdk.MetaSmoke.Tests.Failures;

public sealed class PagedLinkTests
{
    private static readonly IReadOnlyDictionary<string, Func<RestClientHost, Task<int>>> Pagers = new Dictionary<string, Func<RestClientHost, Task<int>>>
    {
        ["OgcFeatures"] = host => CountAsync(host.Client<HonuaOgcFeaturesClient>().GetItemsPagesAsync("parcels")),
        ["Records"] = host => CountAsync(host.Client<HonuaOgcRecordsClient>().GetRecordsPagesAsync("parcels")),
        ["StacItems"] = host => CountAsync(host.Client<HonuaStacClient>().GetItemsPagesAsync("parcels")),
        ["StacSearch"] = host => CountAsync(host.Client<HonuaStacClient>().SearchPagesAsync()),
        ["StacPostSearch"] = host => CountAsync(host.Client<HonuaStacClient>().PostSearchPagesAsync(new StacSearchRequest())),
    };

    public static TheoryData<string> Clients => [.. Pagers.Keys];

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task NextLink_ResolvesAgainstThePageThatCarriesIt(string client)
    {
        var first = (await ReadPagesAsync(client, nextLink: null))[0];
        var last = first.Segments[^1];

        foreach (var link in new[] { "?page=2", last + "?page=2", "./" + last + "?page=2", first.AbsolutePath + "?page=2", first.GetLeftPart(UriPartial.Path) + "?page=2" })
        {
            var requested = await ReadPagesAsync(client, link);

            Assert.Equal([first, new Uri(first, "?page=2")], requested);
        }
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task NextLinkToAnotherServer_IsAnInvalidResponseThatIsNeverRequested(string client)
    {
        foreach (var link in new[] { "https://reader:secret@other.example.test/items", "//reader:secret@other.example.test/items", "https://gis.example.test:444/items" })
        {
            List<Uri> requested = [];
            using var host = new RestClientHost(Pages(link, requested));

            var failure = await Assert.ThrowsAnyAsync<HonuaException>(() => Pagers[client](host));

            Assert.Equal(HonuaFailureKind.InvalidResponse, failure.FailureKind);
            Assert.Single(requested);
            Assert.DoesNotContain("secret", failure.ToString(), StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(Clients))]
    public async Task RelativeLinkOnAPageFromAnotherServer_NamesThatServer(string client)
    {
        var pages = Pages("?page=2", []);
        using var host = new RestClientHost(async (request, token) =>
        {
            var page = await pages(request, token);
            page.RequestMessage = new HttpRequestMessage(HttpMethod.Get, "https://moved.example.test/items");
            return page;
        });

        var failure = await Assert.ThrowsAnyAsync<HonuaException>(() => Pagers[client](host));

        Assert.Contains("(moved.example.test)", failure.Message, StringComparison.Ordinal);
    }

    private static async Task<List<Uri>> ReadPagesAsync(string client, string? nextLink)
    {
        List<Uri> requested = [];
        using var host = new RestClientHost(Pages(nextLink, requested), new() { Address = new("https://gis.example.test/city/gis") });

        Assert.Equal(nextLink is null ? 1 : 2, await Pagers[client](host));

        return requested;
    }

    private static ServerReply Pages(string? nextLink, List<Uri> requested) => (request, _) =>
    {
        requested.Add(request.RequestUri!);
        object[] links = requested.Count == 1 && nextLink is not null ? [new { rel = "next", href = nextLink }] : [];
        var page = JsonSerializer.Serialize(new
        {
            type = "FeatureCollection",
            features = new[] { new { type = "Feature", id = $"{requested.Count}", properties = new { } } },
            links,
        });
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(page, Encoding.UTF8, "application/json") });
    };

    private static async Task<int> CountAsync<T>(IAsyncEnumerable<T> pages)
    {
        var count = 0;
        await foreach (var _ in pages)
        {
            count++;
        }

        return count;
    }
}
