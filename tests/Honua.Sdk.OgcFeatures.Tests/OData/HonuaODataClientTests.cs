// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.OData.Models;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;
using Honua.Sdk.Testing;
using Xunit;

namespace Honua.Sdk.OgcFeatures.Tests.OData;

public sealed class HonuaODataClientTests
{
    [Fact]
    public async Task GetServiceDocumentAndMetadata_ReturnExpectedPayloads()
    {
        var requests = new List<(HttpMethod Method, string Path, string? Version)>();
        using var handler = new MockHttpHandler(req =>
        {
            var version = req.Headers.TryGetValues("OData-Version", out var vals) ? vals.FirstOrDefault() : null;
            requests.Add((req.Method, req.RequestUri!.PathAndQuery, version));
            if (req.RequestUri.AbsolutePath.EndsWith("/$metadata", StringComparison.Ordinal))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("<edmx:Edmx Version=\"4.0\"></edmx:Edmx>", Encoding.UTF8, "application/xml"),
                });
            }

            return Task.FromResult(JsonResponse("""
                {"@odata.context":"https://honua.test/odata/$metadata","value":[{"name":"Layers","kind":"EntitySet","url":"Layers"},{"name":"Features","kind":"EntitySet","url":"Features"}]}
                """));
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaODataClient(http);

        var doc = await client.GetServiceDocumentAsync();
        var metadata = await client.GetMetadataAsync();

        Assert.Equal("https://honua.test/odata/$metadata", doc.Context);
        Assert.Equal(2, doc.EntitySets.Count);
        Assert.Equal("Features", doc.EntitySets[1].Name);
        Assert.Contains("edmx:Edmx", metadata, StringComparison.Ordinal);
        Assert.Equal(
            [(HttpMethod.Get, "/odata", "4.0"), (HttpMethod.Get, "/odata/$metadata", "4.0")],
            requests);
    }

    [Fact]
    public async Task QueryEntitiesAsync_SerializesAllODataQueryOptions()
    {
        string? capturedQuery = null;
        string? capturedPrefer = null;
        using var handler = new MockHttpHandler(req =>
        {
            capturedQuery = req.RequestUri!.PathAndQuery;
            capturedPrefer = req.Headers.TryGetValues("Prefer", out var vals) ? vals.FirstOrDefault() : null;
            return Task.FromResult(JsonResponse("""
                {"@odata.context":"https://honua.test/odata/$metadata#Features","@odata.count":42,"@odata.nextLink":"https://honua.test/odata/Layers(0)/Features?$skiptoken=abc","value":[{"ObjectId":1,"name":"Oak"}]}
                """));
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaODataClient(http);

        var page = await client.QueryEntitiesAsync("Layers(0)/Features", CreateFullQueryOptions());

        Assert.NotNull(capturedQuery);
        Assert.StartsWith("/odata/Layers(0)/Features?", capturedQuery!, StringComparison.Ordinal);
        foreach (var expected in new[]
        {
            "$select=ObjectId%2Cname", "$filter=population%20ge%201000", "$orderby=name%20asc%2CObjectId%20desc",
            "$top=25", "$skip=5", "$count=true", "$expand=Owner", "$search=oak",
            "$apply=filter%28population%20gt%20100%29", "$compute=population%20div%2010%20as%20bucket", "custom=yes",
        })
        {
            Assert.Contains(expected, capturedQuery, StringComparison.Ordinal);
        }

        Assert.Equal("odata.track-changes", capturedPrefer);
        Assert.Equal(42L, page.Count);
        Assert.Equal("Oak", Assert.Single(page.Entities).GetProperty("name").GetString());
        Assert.Equal("https://honua.test/odata/Layers(0)/Features?$skiptoken=abc", page.NextLink?.AbsoluteUri);
    }

    private static ODataQueryOptions CreateFullQueryOptions() => new()
    {
        Select = ["ObjectId", "name"],
        Filter = "population ge 1000",
        OrderBy = ["name asc", "ObjectId desc"],
        Top = 25,
        Skip = 5,
        Count = true,
        Expand = ["Owner"],
        Search = "oak",
        Apply = "filter(population gt 100)",
        Compute = "population div 10 as bucket",
        TrackChanges = true,
        ExtraParameters = new Dictionary<string, string> { ["custom"] = "yes" },
    };

    [Fact]
    public async Task QueryPagesAsync_ResolvesContextRelativeNextLinksAndRejectsCrossOrigin()
    {
        var seenPaths = new List<string>();
        using var handler = new MockHttpHandler(req =>
        {
            seenPaths.Add(req.RequestUri!.PathAndQuery);
            var body = seenPaths.Count switch
            {
                1 => """{"@odata.context":"http://internal-backend:8080/odata/$metadata#Features","value":[{"id":1}],"@odata.nextLink":"Features?$skiptoken=p2"}""",
                2 => """{"@odata.context":"http://internal-backend:8080/odata/$metadata#Features","value":[{"id":2}]}""",
                _ => throw new InvalidOperationException("The last page has no next link."),
            };
            return Task.FromResult(JsonResponse(body));
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaODataClient(http);

        var ids = new List<int>();
        await foreach (var page in client.QueryPagesAsync("Features"))
        {
            ids.AddRange(page.Entities.Select(e => e.GetProperty("id").GetInt32()));
        }

        Assert.Equal([1, 2], ids);
        Assert.Equal(["/odata/Features", "/odata/Features?$skiptoken=p2"], seenPaths);

        await Assert.ThrowsAsync<HonuaODataException>(() =>
            client.QueryNextPageAsync(new Uri("https://evil.example/odata/Features?$skiptoken=stolen")));
        await Assert.ThrowsAsync<HonuaODataException>(() =>
            client.QueryNextPageAsync(new Uri("//evil.example/odata/Features?$skiptoken=stolen", UriKind.Relative)));
        await Assert.ThrowsAsync<HonuaODataException>(() =>
            client.QueryNextPageAsync(new Uri("/\\evil.example/odata/Features", UriKind.Relative)));
        await Assert.ThrowsAsync<HonuaODataException>(() =>
            client.QueryNextPageAsync(new Uri("\\\\evil.example\\odata\\Features", UriKind.RelativeOrAbsolute)));
    }

    [Fact]
    public Task QueryPagesAsync_NextLinkRepeats_Throws()
        => ExpectedFailure.WaitingOnAsync("backlog item NET-051", "No exception was thrown", async () =>
        {
            using var handler = new MockHttpHandler(_ => Task.FromResult(JsonResponse(
                """{"value":[{"id":1}],"@odata.nextLink":"Features?$skiptoken=p2"}""")));
            using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
            var client = new HonuaODataClient(http);

            await Assert.ThrowsAnyAsync<Exception>(async () =>
            {
                await foreach (var _ in client.QueryPagesAsync("Features").Take(10))
                {
                }
            });
        });

    [Fact]
    public async Task RootRelativeContinuationAndEntityIdLinks_ResolveWithoutFileSchemeOnUnix()
    {
        var seenPaths = new List<string>();
        using var handler = new MockHttpHandler(req =>
        {
            seenPaths.Add(req.RequestUri!.PathAndQuery);
            if (req.Method == HttpMethod.Post)
            {
                return Task.FromResult(EntityIdNoContentResponse("/odata/Features(LayerId=0,ObjectId=7)"));
            }

            var body = seenPaths.Count == 1
                ? """{"@odata.context":"/odata/$metadata#Features","value":[{"id":1}],"@odata.nextLink":"/odata/Features?$skiptoken=root2"}"""
                : """{"@odata.context":"https://honua.test/odata/$metadata#Features","value":[{"id":2}]}""";
            return Task.FromResult(JsonResponse(body));
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaODataClient(http);

        var first = await client.QueryEntitiesAsync("Features");
        Assert.NotNull(first.NextLink);
        Assert.False(first.NextLink!.IsAbsoluteUri);
        Assert.Equal("/odata/Features?$skiptoken=root2", first.NextLink.OriginalString);

        var second = await client.QueryNextPageAsync(first.NextLink);
        Assert.Equal(2, Assert.Single(second.Entities).GetProperty("id").GetInt32());

        var callerUriSecond = await client.QueryNextPageAsync(new Uri("/odata/Features?$skiptoken=root2", UriKind.RelativeOrAbsolute));
        Assert.Equal(2, Assert.Single(callerUriSecond.Entities).GetProperty("id").GetInt32());

        using var doc = JsonDocument.Parse("""{"name":"test"}""");
        var writeResult = await client.CreateEntityAsync("Features", new ODataEntityWriteRequest { Payload = doc.RootElement });
        Assert.NotNull(writeResult.Location);
        Assert.False(writeResult.Location!.IsAbsoluteUri);
        Assert.Equal("/odata/Features(LayerId=0,ObjectId=7)", writeResult.Location.OriginalString);
        Assert.Equal(["/odata/Features", "/odata/Features?$skiptoken=root2", "/odata/Features?$skiptoken=root2", "/odata/Features"], seenPaths);
    }

    [Fact]
    public async Task DisallowedResponseNextLinkAndRootRelativeLocationHeader_AreHandledSafely()
    {
        using var badLinkHandler = new MockHttpHandler(_ => Task.FromResult(JsonResponse(
            """{"@odata.context":"/odata/$metadata#Features","value":[],"@odata.nextLink":"//evil.example/odata/Features"}""")));
        using var badLinkHttp = new HttpClient(badLinkHandler) { BaseAddress = new Uri("https://honua.test") };
        await Assert.ThrowsAsync<HonuaODataException>(() => new HonuaODataClient(badLinkHttp).QueryEntitiesAsync("Features"));

        using var relLocHandler = new MockHttpHandler(_ => Task.FromResult(RelativeLocationResponse("/odata/Features(LayerId=0,ObjectId=8)")));
        using var relLocHttp = new HttpClient(relLocHandler) { BaseAddress = new Uri("https://honua.test") };
        using var payload = JsonDocument.Parse("""{"name":"loc"}""");
        var created = await new HonuaODataClient(relLocHttp).CreateEntityAsync("Features", new ODataEntityWriteRequest { Payload = payload.RootElement });
        Assert.NotNull(created.Location);
        Assert.False(created.Location!.IsAbsoluteUri);
        Assert.Equal("/odata/Features(LayerId=0,ObjectId=8)", created.Location.OriginalString);
    }

    [Fact]
    public async Task GetCountAsync_ParsesPlainTextCountAndRejectsMalformedValues()
    {
        var payload = "1234";
        string? capturedPath = null;
        using var handler = new MockHttpHandler(req =>
        {
            capturedPath = req.RequestUri!.PathAndQuery;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "text/plain"),
            });
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaODataClient(http);

        var count = await client.GetCountAsync("Layers(0)/Features", new ODataQueryOptions { Filter = "active eq true" });
        Assert.Equal(1234L, count);
        Assert.Equal("/odata/Layers(0)/Features/$count?$filter=active%20eq%20true", capturedPath);

        payload = "not-a-number";
        await Assert.ThrowsAsync<HonuaODataException>(() => client.GetCountAsync("Layers(0)/Features"));
    }

    [Fact]
    public async Task GetDeltaAndDeltaByLink_SupportsBothOData40DeletedEntityAnd401RemovedTombstones()
    {
        var preferHeaders = new List<string?>();
        var paths = new List<string>();
        using var handler = new MockHttpHandler(req =>
        {
            paths.Add(req.RequestUri!.PathAndQuery);
            preferHeaders.Add(req.Headers.TryGetValues("Prefer", out var vals) ? vals.FirstOrDefault() : null);

            if (req.RequestUri.PathAndQuery.Contains("$deltatoken=tok1", StringComparison.Ordinal))
            {
                return Task.FromResult(JsonResponse("""
                    {"@context":"https://honua.test/odata/$metadata#Features/$delta","@deltaLink":"Layers(0)/Features?$deltatoken=tok2","value":[{"ObjectId":10,"name":"Updated"},{"@id":"Features(LayerId=0,ObjectId=99)","@removed":{"reason":"deleted"},"ObjectId":99},{"@odata.context":"https://honua.test/odata/$metadata#Features/$deletedEntity","id":"Features(LayerId=0,ObjectId=100)","reason":"changed"},{"@context":"https://honua.test/odata/$metadata#Features/$deletedLink","source":"Features(10)","relationship":"Owner","target":"Owners(1)"}]}
                    """));
            }

            return Task.FromResult(JsonResponse("""
                {"@odata.context":"https://honua.test/odata/$metadata#Features","@odata.deltaLink":"Layers(0)/Features?$deltatoken=tok1","value":[{"ObjectId":10,"name":"Initial"}]}
                """));
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaODataClient(http);

        var baseline = await client.GetDeltaAsync("Layers(0)/Features", new ODataQueryOptions { Top = 50 });
        Assert.Single(baseline.Entities);
        Assert.Empty(baseline.RemovedEntities);
        Assert.Equal("/odata/Layers(0)/Features?$deltatoken=tok1", baseline.DeltaLink?.OriginalString);
        Assert.Equal("odata.track-changes", preferHeaders[0]);

        var delta = await client.GetDeltaByLinkAsync(baseline.DeltaLink!);
        Assert.Equal("Updated", Assert.Single(delta.Entities).GetProperty("name").GetString());
        Assert.Equal(2, delta.RemovedEntities.Count);
        Assert.Equal("Features(LayerId=0,ObjectId=99)", delta.RemovedEntities[0].Id);
        Assert.Equal("deleted", delta.RemovedEntities[0].Reason);
        Assert.Equal(99, delta.RemovedEntities[0].Raw.GetProperty("ObjectId").GetInt32());
        Assert.Equal("Features(LayerId=0,ObjectId=100)", delta.RemovedEntities[1].Id);
        Assert.Equal("changed", delta.RemovedEntities[1].Reason);
        Assert.Equal("Features(LayerId=0,ObjectId=100)", delta.RemovedEntities[1].Raw.GetProperty("id").GetString());
        Assert.Null(preferHeaders[1]);
        Assert.Equal(["/odata/Layers(0)/Features?$top=50", "/odata/Layers(0)/Features?$deltatoken=tok1"], paths);
    }

    private static HttpResponseMessage RelativeLocationResponse(string relativeLocation)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Created)
        {
            Content = new StringContent("""{"ObjectId":8}""", Encoding.UTF8, "application/json"),
        };
        response.Headers.TryAddWithoutValidation("Location", relativeLocation);
        return response;
    }

    private static HttpResponseMessage EntityIdNoContentResponse(string entityId)
    {
        var response = new HttpResponseMessage(HttpStatusCode.NoContent);
        response.Headers.TryAddWithoutValidation("OData-EntityId", entityId);
        return response;
    }

    internal static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };
}
