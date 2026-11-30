// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Processes;

namespace Honua.Sdk.Processes.Tests;

public sealed class HonuaGeoprocessingWireContractTests
{
    private const string SampleFeatureCollection = """
        {"type":"FeatureCollection","features":[{"type":"Feature","properties":{"id":1},"geometry":{"type":"Point","coordinates":[-157.86,21.31]}}]}
        """;

    [Fact]
    public async Task BufferAsync_DispatchesByLayerReferenceKind_MatchingServerCatalog()
    {
        var calls = new List<(string ProcessId, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var opts = new HonuaBufferOptions { Distance = 250, Unit = "meters", Dissolve = true, GroupByFields = ["zone"] };

        _ = await client.BufferAsync(HonuaLayerReference.FromCatalogLayer(7, outputCrs: HonuaCrsReference.FromEpsg(3857)), opts);
        _ = await client.BufferAsync(HonuaLayerReference.FromGeoJson(SampleFeatureCollection, HonuaCrsReference.FromEpsg(4326)), opts);
        _ = await client.BufferAsync(HonuaLayerReference.FromArtifact("honua-feature-stream:job-0/out", "customKey"), opts);

        Assert.Equal(3, calls.Count);

        Assert.Equal("analytics.buffer-aggregate", calls[0].ProcessId);
        Assert.Equal("7", calls[0].Inputs.GetProperty("layerId").GetString());
        Assert.Equal("3857", calls[0].Inputs.GetProperty("outSrid").GetString());
        Assert.Equal("250", calls[0].Inputs.GetProperty("distance").GetString());
        Assert.False(calls[0].Inputs.TryGetProperty("input", out _));
        Assert.False(calls[0].Inputs.TryGetProperty("inputGeoJson", out _));

        Assert.Equal("analytics.buffer-aggregate-managed", calls[1].ProcessId);
        Assert.StartsWith("data:application/geo+json;base64,", calls[1].Inputs.GetProperty("input").GetString(), StringComparison.Ordinal);
        Assert.Equal("EPSG:4326", calls[1].Inputs.GetProperty("sourceCrs").GetString());
        Assert.False(calls[1].Inputs.TryGetProperty("layerId", out _));
        Assert.False(calls[1].Inputs.TryGetProperty("inputGeoJson", out _));

        Assert.Equal("analytics.buffer-aggregate-managed", calls[2].ProcessId);
        Assert.Equal("honua-feature-stream:job-0/out", calls[2].Inputs.GetProperty("input").GetString());
        Assert.False(calls[2].Inputs.TryGetProperty("customKey", out _));
        Assert.False(calls[2].Inputs.TryGetProperty("layerId", out _));
    }

    [Fact]
    public async Task DissolveAsync_DispatchesByLayerReferenceKind_MatchingServerCatalog()
    {
        var calls = new List<(string ProcessId, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var opts = new HonuaDissolveOptions { Unit = "kilometers", GroupByFields = ["district"] };

        _ = await client.DissolveAsync(HonuaLayerReference.FromCatalogLayer(12, outputCrs: HonuaCrsReference.FromEpsg(3857)), opts);
        _ = await client.DissolveAsync(HonuaLayerReference.FromGeoJson(SampleFeatureCollection, HonuaCrsReference.FromEpsg(3857)), opts);
        _ = await client.DissolveAsync(HonuaLayerReference.FromArtifact("honua-feature-stream:job-1/out"), opts);

        Assert.Equal(3, calls.Count);

        Assert.Equal("generalization.dissolve", calls[0].ProcessId);
        Assert.Equal("12", calls[0].Inputs.GetProperty("layerId").GetString());
        Assert.Equal("true", calls[0].Inputs.GetProperty("dissolve").GetString());
        Assert.Equal("district", calls[0].Inputs.GetProperty("groupByFields").GetString());
        Assert.False(calls[0].Inputs.TryGetProperty("distance", out _));
        Assert.False(calls[0].Inputs.TryGetProperty("unit", out _));
        Assert.False(calls[0].Inputs.TryGetProperty("input", out _));

        Assert.Equal("analytics.buffer-aggregate-managed", calls[1].ProcessId);
        Assert.StartsWith("data:application/geo+json;base64,", calls[1].Inputs.GetProperty("input").GetString(), StringComparison.Ordinal);
        Assert.Equal("0", calls[1].Inputs.GetProperty("distance").GetString());
        Assert.Equal("kilometers", calls[1].Inputs.GetProperty("unit").GetString());
        Assert.Equal("true", calls[1].Inputs.GetProperty("dissolve").GetString());
        Assert.Equal("district", calls[1].Inputs.GetProperty("groupByFields").GetString());
        Assert.False(calls[1].Inputs.TryGetProperty("inputGeoJson", out _));

        Assert.Equal("analytics.buffer-aggregate-managed", calls[2].ProcessId);
        Assert.Equal("honua-feature-stream:job-1/out", calls[2].Inputs.GetProperty("input").GetString());
        Assert.Equal("0", calls[2].Inputs.GetProperty("distance").GetString());
        Assert.Equal("true", calls[2].Inputs.GetProperty("dissolve").GetString());
    }

    [Fact]
    public async Task Chain_InlineClipThenBuffer_AndCatalogDissolve_DispatchManagedAndCatalogProcesses()
    {
        var calls = new List<(string ProcessId, JsonElement Inputs)>();
        var client = CreateRecordingClient(calls);
        var inline = HonuaLayerReference.FromGeoJson(SampleFeatureCollection, HonuaCrsReference.FromEpsg(4326));
        var mask = HonuaLayerReference.FromGeoJson(SampleFeatureCollection);

        var clipThenBuffer = await client.Chain(inline).Clip(mask).Buffer(500).RunAsync();
        Assert.Equal(["overlay.clip", "analytics.buffer-aggregate-managed"], clipThenBuffer.Steps.Select(s => s.ProcessId));
        Assert.Equal("honua-feature-stream:job-1/layer", calls[1].Inputs.GetProperty("input").GetString());
        Assert.Equal("500", calls[1].Inputs.GetProperty("distance").GetString());

        var catalogDissolve = await client.Chain(HonuaLayerReference.FromCatalogLayer(3)).Dissolve().RunAsync();
        Assert.Equal(["generalization.dissolve"], catalogDissolve.Steps.Select(s => s.ProcessId));
        Assert.Equal("3", calls[2].Inputs.GetProperty("layerId").GetString());
        Assert.False(calls[2].Inputs.TryGetProperty("distance", out _));
    }

    [Fact]
    public async Task BufferAndDissolve_FailFastWithArgumentException_OnQueryResultInput()
    {
        var client = CreateThrowingClient();
        var queryResult = HonuaLayerReference.FromQueryResult("qr-42");

        await Assert.ThrowsAsync<ArgumentException>(() => client.BufferAsync(queryResult, 100));
        await Assert.ThrowsAsync<ArgumentException>(() => client.DissolveAsync(queryResult));
        await Assert.ThrowsAsync<ArgumentException>(() => client.Chain(queryResult).Buffer(100).RunAsync());
        await Assert.ThrowsAsync<ArgumentException>(() => client.Chain(queryResult).Dissolve().RunAsync());
    }

    [Theory]
    [InlineData(HonuaLayerReferenceKind.CatalogLayer)]
    [InlineData(HonuaLayerReferenceKind.QueryResult)]
    public async Task Overlays_FailFastWithArgumentException_OnUnsupportedPrimaryInputKind(HonuaLayerReferenceKind kind)
    {
        var client = CreateThrowingClient();
        var primary = kind == HonuaLayerReferenceKind.CatalogLayer
            ? HonuaLayerReference.FromCatalogLayer(5)
            : HonuaLayerReference.FromQueryResult("qr-99");
        var secondary = HonuaLayerReference.FromGeoJson(SampleFeatureCollection);

        await Assert.ThrowsAsync<ArgumentException>(() => client.ClipAsync(primary, secondary));
        await Assert.ThrowsAsync<ArgumentException>(() => client.IntersectAsync(primary, secondary));
        await Assert.ThrowsAsync<ArgumentException>(() => client.UnionAsync(primary, secondary));
        await Assert.ThrowsAsync<ArgumentException>(() => client.EraseAsync(primary, secondary));

        await Assert.ThrowsAsync<ArgumentException>(() => client.Chain(primary).Clip(secondary).RunAsync());
        await Assert.ThrowsAsync<ArgumentException>(() => client.Chain(primary).Intersect(secondary).RunAsync());
        await Assert.ThrowsAsync<ArgumentException>(() => client.Chain(primary).Union(secondary).RunAsync());
        await Assert.ThrowsAsync<ArgumentException>(() => client.Chain(primary).Erase(secondary).RunAsync());
    }

    [Theory]
    [InlineData(HonuaLayerReferenceKind.CatalogLayer)]
    [InlineData(HonuaLayerReferenceKind.QueryResult)]
    public async Task Overlays_FailFastWithArgumentException_OnUnsupportedSecondaryInputKind(HonuaLayerReferenceKind kind)
    {
        var client = CreateThrowingClient();
        var primary = HonuaLayerReference.FromGeoJson(SampleFeatureCollection);
        var secondary = kind == HonuaLayerReferenceKind.CatalogLayer
            ? HonuaLayerReference.FromCatalogLayer(5)
            : HonuaLayerReference.FromQueryResult("qr-99");

        await Assert.ThrowsAsync<ArgumentException>(() => client.ClipAsync(primary, secondary));
        await Assert.ThrowsAsync<ArgumentException>(() => client.IntersectAsync(primary, secondary));
        await Assert.ThrowsAsync<ArgumentException>(() => client.UnionAsync(primary, secondary));
        await Assert.ThrowsAsync<ArgumentException>(() => client.EraseAsync(primary, secondary));
        Assert.Throws<ArgumentException>(() => client.Chain(primary).Clip(secondary));
    }

    private static HonuaProcessesClient CreateRecordingClient(List<(string ProcessId, JsonElement Inputs)> calls)
    {
        var stepCounter = 0;
        var handler = new DelegateHandler((request, body) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Post && path.EndsWith("/execution", StringComparison.Ordinal))
            {
                stepCounter++;
                var processId = path.Split('/', StringSplitOptions.RemoveEmptyEntries)[^2];
                calls.Add((processId, JsonElement.Parse(body!).GetProperty("inputs")));
                return JsonResponse(HttpStatusCode.Created, $$"""{"jobID":"job-{{stepCounter}}","status":"successful"}""");
            }

            if (request.Method == HttpMethod.Get && path.EndsWith("/results", StringComparison.Ordinal))
            {
                var jobId = path.Split('/', StringSplitOptions.RemoveEmptyEntries)[^2];
                return JsonResponse(HttpStatusCode.OK, $$$"""{"output":{"href":"honua-feature-stream:{{{jobId}}}/layer"}}""");
            }

            return JsonResponse(HttpStatusCode.NotFound, """{"title":"Not Found"}""");
        });

        return new HonuaProcessesClient(new HttpClient(handler) { BaseAddress = new Uri("https://example.test") });
    }

    private static HonuaProcessesClient CreateThrowingClient()
    {
        var handler = new DelegateHandler((_, _) => throw new InvalidOperationException("HTTP call must not be made."));
        return new HonuaProcessesClient(new HttpClient(handler) { BaseAddress = new Uri("https://example.test") });
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string json)
        => new(statusCode) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class DelegateHandler(Func<HttpRequestMessage, string?, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return responder(request, body);
        }
    }
}
