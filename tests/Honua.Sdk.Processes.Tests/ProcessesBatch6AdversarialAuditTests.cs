// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Processes.Enrichment;

namespace Honua.Sdk.Processes.Tests;

public sealed class ProcessesBatch6AdversarialAuditTests
{
    [Fact]
    public async Task EnrichAsync_MalformedJson_ThrowsHonuaHttpException()
    {
        using var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{not-json", Encoding.UTF8, "application/geo+json"),
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaEnrichmentClient(http);

        await Assert.ThrowsAsync<HonuaHttpException>(() =>
            client.EnrichAsync(new EnrichmentRequest { DatasetId = "census-2020" }));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void ResolveNearStep_RejectsNonPositiveSearchRadius(double radius)
    {
        var input = HonuaLayerReference.FromGeoJson("""{"type":"FeatureCollection","features":[]}""");
        var near = HonuaLayerReference.FromGeoJson("""{"type":"FeatureCollection","features":[]}""");

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            HonuaGeoprocessingFluentExtensions.ResolveNearStep(
                input,
                new HonuaNearRequest { NearLayer = near, SearchRadius = radius }));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public async Task NearTableAsync_RejectsNonPositiveSearchRadius(double radius)
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, System.Text.Json.JsonElement Inputs)>();
        var client = RecordingProcessesTestFixture.CreateRecordingClient(calls);
        var input = HonuaLayerReference.FromGeoJson("""{"type":"FeatureCollection","features":[]}""");
        var near = HonuaLayerReference.FromGeoJson("""{"type":"FeatureCollection","features":[]}""");

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            client.NearTableAsync(
                input,
                new HonuaNearTableRequest { NearLayer = near, SearchRadius = radius }));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
