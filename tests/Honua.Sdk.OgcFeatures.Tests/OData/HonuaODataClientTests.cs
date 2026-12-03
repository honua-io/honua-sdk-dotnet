// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.OData.Extensions;
using Honua.Sdk.OgcFeatures.OData.Models;
using Honua.Sdk.OgcFeatures.Tests.Fixtures;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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

        var page = await client.QueryEntitiesAsync("Layers(0)/Features", new ODataQueryOptions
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
        });

        Assert.NotNull(capturedQuery);
        Assert.StartsWith("/odata/Layers(0)/Features?", capturedQuery!, StringComparison.Ordinal);
        Assert.Contains("$select=ObjectId%2Cname", capturedQuery, StringComparison.Ordinal);
        Assert.Contains("$filter=population%20ge%201000", capturedQuery, StringComparison.Ordinal);
        Assert.Contains("$orderby=name%20asc%2CObjectId%20desc", capturedQuery, StringComparison.Ordinal);
        Assert.Contains("$top=25", capturedQuery, StringComparison.Ordinal);
        Assert.Contains("$skip=5", capturedQuery, StringComparison.Ordinal);
        Assert.Contains("$count=true", capturedQuery, StringComparison.Ordinal);
        Assert.Contains("$expand=Owner", capturedQuery, StringComparison.Ordinal);
        Assert.Contains("$search=oak", capturedQuery, StringComparison.Ordinal);
        Assert.Contains("$apply=filter%28population%20gt%20100%29", capturedQuery, StringComparison.Ordinal);
        Assert.Contains("$compute=population%20div%2010%20as%20bucket", capturedQuery, StringComparison.Ordinal);
        Assert.Contains("custom=yes", capturedQuery, StringComparison.Ordinal);
        Assert.Equal("odata.track-changes", capturedPrefer);
        Assert.Equal(42L, page.Count);
        Assert.Single(page.Entities);
        Assert.Equal("Oak", page.Entities[0].GetProperty("name").GetString());
        Assert.Equal("https://honua.test/odata/Layers(0)/Features?$skiptoken=abc", page.NextLink?.AbsoluteUri);
    }

    [Fact]
    public async Task QueryPagesAsync_FollowsNextLinksAndStopsOnCycleOrCrossOrigin()
    {
        var call = 0;
        using var handler = new MockHttpHandler(_ =>
        {
            call++;
            var body = call switch
            {
                1 => """{"value":[{"id":1}],"@odata.nextLink":"https://honua.test/odata/Features?$skiptoken=p2"}""",
                2 => """{"value":[{"id":2}],"@odata.nextLink":"https://honua.test/odata/Features?$skiptoken=p2"}""",
                _ => throw new InvalidOperationException("Cycle should have stopped pagination."),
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
        Assert.Equal(2, call);

        await Assert.ThrowsAsync<HonuaODataException>(() =>
            client.QueryNextPageAsync(new Uri("https://evil.example/odata/Features?$skiptoken=stolen")));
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
    public async Task GetDeltaAndDeltaByLink_SeparatesLiveEntitiesAndRemovedTombstones()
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
                    {"@odata.context":"https://honua.test/odata/$metadata#Features/$delta","@odata.deltaLink":"https://honua.test/odata/Layers(0)/Features?$deltatoken=tok2","value":[{"ObjectId":10,"name":"Updated"},{"@odata.id":"Features(LayerId=0,ObjectId=99)","@removed":{"reason":"deleted"},"ObjectId":99}]}
                    """));
            }

            return Task.FromResult(JsonResponse("""
                {"@odata.context":"https://honua.test/odata/$metadata#Features","@odata.deltaLink":"https://honua.test/odata/Layers(0)/Features?$deltatoken=tok1","value":[{"ObjectId":10,"name":"Initial"}]}
                """));
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaODataClient(http);

        var baseline = await client.GetDeltaAsync("Layers(0)/Features", new ODataQueryOptions { Top = 50 });
        Assert.Single(baseline.Entities);
        Assert.Empty(baseline.RemovedEntities);
        Assert.NotNull(baseline.DeltaLink);
        Assert.Equal("odata.track-changes", preferHeaders[0]);

        var delta = await client.GetDeltaByLinkAsync(baseline.DeltaLink!);
        Assert.Single(delta.Entities);
        Assert.Equal("Updated", delta.Entities[0].GetProperty("name").GetString());
        var removed = Assert.Single(delta.RemovedEntities);
        Assert.Equal("Features(LayerId=0,ObjectId=99)", removed.Id);
        Assert.Equal("deleted", removed.Reason);
        Assert.Equal(99, removed.Raw.GetProperty("ObjectId").GetInt32());
        Assert.Null(preferHeaders[1]);
    }

    [Fact]
    public async Task CrudOperations_SendExpectedMethodsPathsHeadersAndPayloads()
    {
        var captured = new List<(HttpMethod Method, string Path, string? IfMatch, string? Body)>();
        using var handler = new MockHttpHandler(async req =>
        {
            var ifMatch = req.Headers.TryGetValues("If-Match", out var vals) ? vals.FirstOrDefault() : null;
            var body = req.Content is null ? null : await req.Content.ReadAsStringAsync();
            captured.Add((req.Method, req.RequestUri!.PathAndQuery, ifMatch, body));

            if (req.Method == HttpMethod.Post)
            {
                var created = new HttpResponseMessage(HttpStatusCode.Created)
                {
                    Content = new StringContent("""{"ObjectId":7,"name":"Created"}""", Encoding.UTF8, "application/json"),
                };
                created.Headers.ETag = new EntityTagHeaderValue("\"v1\"");
                created.Headers.Location = new Uri("https://honua.test/odata/Features(LayerId=0,ObjectId=7)");
                return created;
            }

            if (req.Method == HttpMethod.Put)
            {
                var replaced = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("""{"ObjectId":7,"name":"Replaced"}""", Encoding.UTF8, "application/json"),
                };
                replaced.Headers.ETag = new EntityTagHeaderValue("\"v2\"");
                return replaced;
            }

            if (req.Method == HttpMethod.Patch || req.Method == HttpMethod.Delete)
            {
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return JsonResponse("""{"ObjectId":7,"name":"Fetched"}""");
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaODataClient(http);
        var key = ODataEntityKey.ForFeature(layerId: 0, objectId: 7);

        using var createDoc = JsonDocument.Parse("""{"name":"Created"}""");
        var created = await client.CreateEntityAsync("Layers(0)/Features", new ODataEntityWriteRequest
        {
            Payload = createDoc.RootElement,
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal("\"v1\"", created.ETag);
        Assert.Equal("https://honua.test/odata/Features(LayerId=0,ObjectId=7)", created.Location?.AbsoluteUri);
        Assert.Equal(7, created.Entity!.Value.GetProperty("ObjectId").GetInt32());

        var fetched = await client.GetEntityAsync(key);
        Assert.Equal("Fetched", fetched.Entity!.Value.GetProperty("name").GetString());

        using var putDoc = JsonDocument.Parse("""{"name":"Replaced"}""");
        var updated = await client.UpdateEntityAsync(key, new ODataEntityWriteRequest
        {
            Payload = putDoc.RootElement,
            Options = new ODataWriteOptions { IfMatch = "\"v1\"" },
        });
        Assert.Equal("\"v2\"", updated.ETag);

        using var patchDoc = JsonDocument.Parse("""{"name":"Patched"}""");
        var patched = await client.PatchEntityAsync(key, new ODataEntityWriteRequest
        {
            Payload = patchDoc.RootElement,
            Options = new ODataWriteOptions { IfMatch = "\"v2\"" },
        });
        Assert.Equal(HttpStatusCode.NoContent, patched.StatusCode);
        Assert.Null(patched.Entity);

        await client.DeleteEntityAsync(key, new ODataWriteOptions { IfMatch = "\"v2\"" });

        Assert.Equal(5, captured.Count);
        Assert.Equal((HttpMethod.Post, "/odata/Layers(0)/Features", null), (captured[0].Method, captured[0].Path, captured[0].IfMatch));
        Assert.Equal((HttpMethod.Get, "/odata/Features(LayerId=0,ObjectId=7)", null), (captured[1].Method, captured[1].Path, captured[1].IfMatch));
        Assert.Equal((HttpMethod.Put, "/odata/Features(LayerId=0,ObjectId=7)", "\"v1\""), (captured[2].Method, captured[2].Path, captured[2].IfMatch));
        Assert.Equal((HttpMethod.Patch, "/odata/Features(LayerId=0,ObjectId=7)", "\"v2\""), (captured[3].Method, captured[3].Path, captured[3].IfMatch));
        Assert.Equal((HttpMethod.Delete, "/odata/Features(LayerId=0,ObjectId=7)", "\"v2\""), (captured[4].Method, captured[4].Path, captured[4].IfMatch));
    }

    [Fact]
    public async Task ErrorEnvelopesAndBoundsAndPathValidation_ThrowTypedExceptions()
    {
        using var errorHandler = new MockHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Conflict)
        {
            Content = new StringContent("""{"error":{"code":"ConcurrentUpdate","message":"Row changed under lock."}}""", Encoding.UTF8, "application/json"),
        }));
        using var errorHttp = new HttpClient(errorHandler) { BaseAddress = new Uri("https://honua.test") };
        var errorClient = new HonuaODataClient(errorHttp);

        using var doc = JsonDocument.Parse("""{"name":"x"}""");
        var ex = await Assert.ThrowsAsync<HonuaODataException>(() =>
            errorClient.PatchEntityAsync(ODataEntityKey.ForFeature(0, 1), new ODataEntityWriteRequest { Payload = doc.RootElement }));
        Assert.Equal(HttpStatusCode.Conflict, ex.StatusCode);
        Assert.Equal("ConcurrentUpdate", ex.ErrorCode);
        Assert.Equal("Row changed under lock.", ex.Message);
        Assert.Equal(HonuaFailureKind.Conflict, ex.FailureReceipt?.Kind);

        using var bigHandler = new MockHttpHandler(_ => Task.FromResult(JsonResponse(new string('a', 1024))));
        using var bigHttp = new HttpClient(bigHandler) { BaseAddress = new Uri("https://honua.test") };
        var boundedClient = new HonuaODataClient(bigHttp, new HonuaODataClientOptions { MaxResponseBytes = 128 });
        await Assert.ThrowsAsync<HonuaODataException>(() => boundedClient.QueryEntitiesAsync("Features"));

        await Assert.ThrowsAsync<ArgumentException>(() => errorClient.QueryEntitiesAsync("../admin"));
        await Assert.ThrowsAsync<ArgumentException>(() => errorClient.GetEntityAsync(new ODataEntityKey("Features", "1/../../secret")));
    }

    [Fact]
    public async Task CancellationToken_PropagatesToHttpTransport()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        using var handler = new MockHttpHandler((_, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(JsonResponse("""{"value":[]}"""));
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaODataClient(http);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.QueryEntitiesAsync("Features", cancellationToken: cts.Token));
    }

    [Fact]
    public void DiRegistration_SupportsActionUriAndConfigurationSection()
    {
        var services = new ServiceCollection();
        services.AddHonuaOData(new Uri("https://honua.test"), o => o.ApiKey = "secret-key");
        using var provider = services.BuildServiceProvider();
        Assert.IsType<HonuaODataClient>(provider.GetRequiredService<IHonuaODataClient>());

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["OData:BaseAddress"] = "https://honua.test" })
            .Build();
        var configServices = new ServiceCollection();
        configServices.AddHonuaOData(config.GetSection("OData"));
        using var configProvider = configServices.BuildServiceProvider();
        Assert.IsType<HonuaODataClient>(configProvider.GetRequiredService<IHonuaODataClient>());

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaOData(o =>
        {
            o.BaseAddress = new Uri("https://honua.test");
            o.MaxResponseBytes = 0;
        }));
    }

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };
}
