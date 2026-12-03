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
using Microsoft.Extensions.Options;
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
    public async Task QueryPagesAsync_ResolvesContextRelativeNextLinksAndStopsOnCycleOrCrossOrigin()
    {
        var seenPaths = new List<string>();
        using var handler = new MockHttpHandler(req =>
        {
            seenPaths.Add(req.RequestUri!.PathAndQuery);
            var body = seenPaths.Count switch
            {
                1 => """{"@odata.context":"http://internal-backend:8080/odata/$metadata#Features","value":[{"id":1}],"@odata.nextLink":"Features?$skiptoken=p2"}""",
                2 => """{"@odata.context":"http://internal-backend:8080/odata/$metadata#Features","value":[{"id":2}],"@odata.nextLink":"Features?$skiptoken=p2"}""",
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

    [Fact]
    public async Task CrudOperations_SendExpectedMethodsPathsHeadersAndPayloads()
    {
        var captured = new List<(HttpMethod Method, string Path, string? IfMatch, string? Body)>();
        using var handler = CreateCrudMockHandler(captured);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaODataClient(http);
        var key = ODataEntityKey.ForFeature(layerId: 0, objectId: 7);

        using var createDoc = JsonDocument.Parse("""{"name":"Created"}""");
        var created = await client.CreateEntityAsync("Layers(0)/Features", new ODataEntityWriteRequest { Payload = createDoc.RootElement });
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
    public void DiRegistration_SupportsActionUriAndProtocolConfigurationOptions()
    {
        var services = new ServiceCollection();
        services.AddHonuaOData(new Uri("https://honua.test"), o => o.ApiKey = "secret-key");
        using var provider = services.BuildServiceProvider();
        Assert.IsType<HonuaODataClient>(provider.GetRequiredService<IHonuaODataClient>());

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["OData:BaseAddress"] = "https://honua.test",
                ["OData:BasePath"] = "/custom/odata",
                ["OData:MaxResponseBytes"] = "4096",
                ["OData:MaxAutoPages"] = "12",
            })
            .Build();
        var configServices = new ServiceCollection();
        configServices.AddHonuaOData(config.GetSection("OData"));
        using var configProvider = configServices.BuildServiceProvider();
        Assert.IsType<HonuaODataClient>(configProvider.GetRequiredService<IHonuaODataClient>());
        var bound = configProvider.GetRequiredService<IOptions<HonuaODataClientOptions>>().Value;
        Assert.Equal("/custom/odata", bound.BasePath);
        Assert.Equal(4096L, bound.MaxResponseBytes);
        Assert.Equal(12, bound.MaxAutoPages);

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaOData(o =>
        {
            o.BaseAddress = new Uri("https://honua.test");
            o.MaxResponseBytes = 0;
        }));
    }

    private static MockHttpHandler CreateCrudMockHandler(List<(HttpMethod Method, string Path, string? IfMatch, string? Body)> captured)
        => new(async req =>
        {
            var ifMatch = req.Headers.TryGetValues("If-Match", out var vals) ? vals.FirstOrDefault() : null;
            var body = req.Content is null ? null : await req.Content.ReadAsStringAsync();
            captured.Add((req.Method, req.RequestUri!.PathAndQuery, ifMatch, body));
            return BuildCrudResponse(req.Method);
        });

    private static HttpResponseMessage BuildCrudResponse(HttpMethod method)
    {
        if (method == HttpMethod.Post)
        {
            var created = new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("""{"ObjectId":7,"name":"Created"}""", Encoding.UTF8, "application/json"),
            };
            created.Headers.ETag = new EntityTagHeaderValue("\"v1\"");
            created.Headers.Location = new Uri("https://honua.test/odata/Features(LayerId=0,ObjectId=7)");
            return created;
        }

        if (method == HttpMethod.Put)
        {
            var replaced = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"ObjectId":7,"name":"Replaced"}""", Encoding.UTF8, "application/json"),
            };
            replaced.Headers.ETag = new EntityTagHeaderValue("\"v2\"");
            return replaced;
        }

        if (method == HttpMethod.Patch || method == HttpMethod.Delete)
        {
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        return JsonResponse("""{"ObjectId":7,"name":"Fetched"}""");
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

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };
}
