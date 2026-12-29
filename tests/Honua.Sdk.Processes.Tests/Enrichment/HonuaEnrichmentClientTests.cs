// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Processes.Enrichment;

namespace Honua.Sdk.Processes.Tests.Enrichment;

public sealed class HonuaEnrichmentClientTests
{
    [Fact]
    public async Task DiscoveryAndEnrichEndpoints_SendExpectedRequestsAndParseResponses()
    {
        string? capturedBody = null;
        using var handler = new StubHandler(async (req, ct) =>
        {
            if (req.Content is not null)
            {
                capturedBody = await req.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            }

            return (req.Method.Method, req.RequestUri!.AbsolutePath) switch
            {
                ("GET", "/api/enrich/catalog") => Json("""{"datasets":[{"key":"pop","displayName":"Population","defaultPredicate":"intersects","attributes":["total"]}]}"""),
                ("GET", "/api/enrich/datasets") => Json("""{"datasets":[{"id":"census-2020","title":"Census","category":"demographics","layerId":9,"defaultPredicate":"intersects","minimumEdition":"Pro","source":"managed","attribution":"Honua"}]}"""),
                ("GET", "/api/enrich/datasets/census-2020") => Json("""{"id":"census-2020","title":"Census","category":"demographics","layerId":9,"defaultPredicate":"intersects","minimumEdition":"Pro","source":"managed","attribution":"Honua"}"""),
                ("POST", "/api/enrich") => Json("""{"type":"FeatureCollection","attribution":"Honua","features":[]}""", "application/geo+json"),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaEnrichmentClient(http);

        var catalog = await client.ListCatalogAsync();
        var datasets = await client.ListDatasetsAsync();
        var dataset = await client.GetDatasetAsync("census-2020");
        var enriched = await client.EnrichAsync(new EnrichmentRequest
        {
            DatasetId = "census-2020",
            SourceLayerId = 3,
            Predicate = "dwithin",
            DistanceMeters = 250,
            OutputFields = ["total"],
        });

        Assert.Equal("pop", Assert.Single(catalog.Datasets).Key);
        Assert.Equal("census-2020", Assert.Single(datasets.Datasets).Id);
        Assert.Equal("Honua", dataset.Attribution);
        Assert.Equal("FeatureCollection", enriched.GeoJson.GetProperty("type").GetString());
        Assert.Contains("\"datasetId\":\"census-2020\"", capturedBody, StringComparison.Ordinal);
        Assert.Contains("\"distanceMeters\":250", capturedBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task InvalidDatasetAndEnrichRequests_AreRejectedBeforeSending()
    {
        var calls = 0;
        using var handler = new StubHandler(_ => { calls++; return new HttpResponseMessage(HttpStatusCode.OK); });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaEnrichmentClient(http);

        await Assert.ThrowsAsync<ArgumentException>(() => client.GetDatasetAsync("../admin"));
        await Assert.ThrowsAsync<ArgumentException>(() => client.EnrichAsync(new EnrichmentRequest()));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.EnrichAsync(new EnrichmentRequest { DatasetId = "x", DistanceMeters = 0 }));
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task OversizedResponse_ThrowsHonuaHttpException()
    {
        using var handler = new StubHandler(_ => Json("{\"datasets\":[],\"pad\":\"" + new string('z', 200) + "\"}"));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaEnrichmentClient(http, maxResponseBytes: 32);

        await Assert.ThrowsAsync<HonuaHttpException>(() => client.ListCatalogAsync());
    }

    private static HttpResponseMessage Json(string body, string mediaType = "application/json")
        => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, mediaType) };

    private sealed class StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond)
            : this((req, _) => Task.FromResult(respond(req)))
        {
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => respond(request, cancellationToken);
    }
}
