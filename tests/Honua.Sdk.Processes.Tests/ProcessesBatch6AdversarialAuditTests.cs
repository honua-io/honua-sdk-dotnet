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
    [InlineData(-10)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public void ResolveNearStep_RejectsNegativeOrNonFiniteSearchRadius(double radius)
    {
        var input = HonuaLayerReference.FromGeoJson("""{"type":"FeatureCollection","features":[]}""");
        var near = HonuaLayerReference.FromGeoJson("""{"type":"FeatureCollection","features":[]}""");

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            HonuaGeoprocessingFluentExtensions.ResolveNearStep(
                input,
                new HonuaNearRequest { NearLayer = near, SearchRadius = radius }));
    }

    [Fact]
    public void ResolveNearStep_AllowsZeroSearchRadiusForUnboundedSearch()
    {
        var input = HonuaLayerReference.FromGeoJson("""{"type":"FeatureCollection","features":[]}""");
        var near = HonuaLayerReference.FromGeoJson("""{"type":"FeatureCollection","features":[]}""");

        var (_, inputs) = HonuaGeoprocessingFluentExtensions.ResolveNearStep(
            input,
            new HonuaNearRequest { NearLayer = near, SearchRadius = 0 });

        Assert.Equal("0", inputs["searchRadius"].GetString());
    }

    [Theory]
    [InlineData(-10)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    public async Task NearTableAsync_RejectsNegativeOrNonFiniteSearchRadius(double radius)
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

    [Fact]
    public async Task NearTableAsync_AllowsZeroSearchRadiusForUnboundedSearch()
    {
        var calls = new List<(string ProcessId, string? IdempotencyKey, System.Text.Json.JsonElement Inputs)>();
        var client = RecordingProcessesTestFixture.CreateRecordingClient(calls);
        var input = HonuaLayerReference.FromGeoJson("""{"type":"FeatureCollection","features":[]}""");
        var near = HonuaLayerReference.FromGeoJson("""{"type":"FeatureCollection","features":[]}""");

        _ = await client.NearTableAsync(
            input,
            new HonuaNearTableRequest { NearLayer = near, SearchRadius = 0 });

        Assert.Equal("0", Assert.Single(calls).Inputs.GetProperty("searchRadius").GetString());
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
