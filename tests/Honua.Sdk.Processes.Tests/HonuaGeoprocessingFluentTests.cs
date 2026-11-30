// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Processes;
using Honua.Sdk.Processes.Models;

namespace Honua.Sdk.Processes.Tests;

public sealed class HonuaGeoprocessingFluentTests
{
    private const string SampleFeatureCollection = """
        {"type":"FeatureCollection","features":[{"type":"Feature","properties":{"id":1},"geometry":{"type":"Point","coordinates":[-157.86,21.31]}}]}
        """;

    [Fact]
    public void CrsReference_FromEpsgAndFromCode_NormalizeAndValidate()
    {
        var epsg = HonuaCrsReference.FromEpsg(4326);
        Assert.Equal(4326, epsg.Srid);
        Assert.Equal("EPSG:4326", epsg.Code);
        Assert.Equal("4326", epsg.ToSridString());

        var parsed = HonuaCrsReference.FromCode("epsg:3857");
        Assert.Equal(3857, parsed.Srid);
        Assert.Equal("EPSG:3857", parsed.Code);

        var crs84 = HonuaCrsReference.FromCode("OGC:CRS84");
        Assert.Null(crs84.Srid);
        Assert.Equal("OGC:CRS84", crs84.Code);
        Assert.Throws<InvalidOperationException>(() => crs84.ToSridString());
        Assert.Throws<ArgumentOutOfRangeException>(() => HonuaCrsReference.FromEpsg(0));
    }

    [Fact]
    public void LayerReference_FactoriesProjectCanonicalWireInputs()
    {
        var catalog = HonuaLayerReference.FromCatalogLayer(
            7,
            new HonuaLayerSelection
            {
                Where = "status = 'open'",
                ObjectIds = [10, 20],
                Bbox = [-158.0, 21.0, -157.0, 22.0],
                OutFields = ["id", "name"]
            },
            HonuaCrsReference.FromEpsg(3857));

        var catalogInputs = catalog.ToInputs();
        Assert.Equal("7", catalogInputs["layerId"].GetString());
        Assert.Equal("status = 'open'", catalogInputs["where"].GetString());
        Assert.Equal("10,20", catalogInputs["objectIds"].GetString());
        Assert.Equal("-158,21,-157,22", catalogInputs["bbox"].GetString());
        Assert.Equal("id,name", catalogInputs["outFields"].GetString());
        Assert.Equal("3857", catalogInputs["outSrid"].GetString());

        var geoJson = HonuaLayerReference.FromGeoJson(SampleFeatureCollection, HonuaCrsReference.FromEpsg(4326));
        var geoInputs = geoJson.ToInputs();
        Assert.Contains("FeatureCollection", geoInputs["inputGeoJson"].GetString(), StringComparison.Ordinal);
        Assert.Equal("EPSG:4326", geoInputs["sourceCrs"].GetString());

        var resultDoc = new HonuaProcessResults
        {
            Outputs = new Dictionary<string, JsonElement>
            {
                ["output"] = JsonElement.Parse("""{"href":"honua-feature-stream:job-1/out"}""")
            }
        };
        var fromResult = HonuaLayerReference.FromResult(resultDoc);
        Assert.Equal("honua-feature-stream:job-1/out", fromResult.ArtifactReference);
        Assert.Equal("honua-feature-stream:job-1/out", fromResult.ToInputs()["input"].GetString());
    }

    [Fact]
    public void LayerDestination_ValidatesIdentifiersAndUpsertKeys()
    {
        var destination = HonuaLayerDestination.Create(
            "buffered_parcels",
            3857,
            new HonuaLayerDestinationOptions
            {
                LoadMode = HonuaLayerLoadMode.Upsert,
                KeyFields = ["parcel_id", "version"],
                Schema = "analytics",
                GeometryColumn = "shape",
                BatchId = "batch-99"
            });

        var inputs = destination.ToInputs();
        Assert.Equal("buffered_parcels", inputs["layer"].GetString());
        Assert.Equal("3857", inputs["targetSrid"].GetString());
        Assert.Equal("upsert", inputs["loadMode"].GetString());
        Assert.Equal("parcel_id,version", inputs["keyFields"].GetString());
        Assert.Equal("analytics", inputs["schema"].GetString());
        Assert.Equal("shape", inputs["geometryColumn"].GetString());
        Assert.Equal("batch-99", inputs["batchId"].GetString());

        Assert.Throws<ArgumentException>(() => HonuaLayerDestination.Create("bad-name", 4326));
        Assert.Throws<ArgumentException>(() => HonuaLayerDestination.Create(
            "valid_name",
            4326,
            new HonuaLayerDestinationOptions { LoadMode = HonuaLayerLoadMode.Upsert }));
    }

    [Fact]
    public async Task Chain_ExecutesBufferClipDissolvePersist_WithDerivedIdempotencyKeysAndChainedArtifacts()
    {
        var recorded = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        using var http = new HttpClient(CreateChainHandler(recorded)) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaProcessesClient(http);
        var crs = HonuaCrsReference.FromEpsg(3857);
        var input = HonuaLayerReference.FromCatalogLayer(5, outputCrs: crs);
        var clipMask = HonuaLayerReference.FromGeoJson(SampleFeatureCollection);

        var result = await client
            .Chain(input, new HonuaGeoprocessingChainOptions { Crs = crs, IdempotencyPrefix = "run-42" })
            .Buffer(250, new HonuaBufferOptions { Unit = "meters", Dissolve = true, GroupByFields = ["zone"] })
            .Clip(clipMask)
            .Dissolve(new HonuaDissolveOptions { GroupByFields = ["district"] })
            .Persist("published_parcels")
            .RunAsync();

        Assert.Equal(4, result.Steps.Count);
        Assert.Equal(["job-1", "job-2", "job-3", "job-4"], result.JobIds);
        Assert.Equal("job-4", result.LastJob.JobId);
        AssertBufferAndClipSteps(recorded);
        AssertDissolveAndPersistSteps(recorded);
    }

    private static RecordingProcessesHandler CreateChainHandler(
        List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)> recorded)
    {
        var stepCounter = 0;
        return new RecordingProcessesHandler((request, body) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Post && path.EndsWith("/execution", StringComparison.Ordinal))
            {
                stepCounter++;
                var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
                request.Headers.TryGetValues("Idempotency-Key", out var keyValues);
                recorded.Add((segments[^2], keyValues?.FirstOrDefault(), JsonElement.Parse(body!).GetProperty("inputs")));
                return JsonResponse(HttpStatusCode.Created, $$"""{"jobID":"job-{{stepCounter}}","status":"successful"}""");
            }

            if (request.Method == HttpMethod.Get && path.EndsWith("/results", StringComparison.Ordinal))
            {
                var jobId = path.Split('/', StringSplitOptions.RemoveEmptyEntries)[^2];
                return JsonResponse(HttpStatusCode.OK, $$$"""{"output":{"href":"honua-feature-stream:{{{jobId}}}/layer"}}""");
            }

            return JsonResponse(HttpStatusCode.NotFound, """{"title":"Not Found"}""");
        });
    }

    private static void AssertBufferAndClipSteps(
        IReadOnlyList<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)> recorded)
    {
        Assert.Equal("analytics.buffer-aggregate", recorded[0].ProcessId);
        Assert.Equal("run-42-1-buffer", recorded[0].IdempotencyKey);
        Assert.Equal("5", recorded[0].Inputs.GetProperty("layerId").GetString());
        Assert.Equal("250", recorded[0].Inputs.GetProperty("distance").GetString());
        Assert.Equal("true", recorded[0].Inputs.GetProperty("dissolve").GetString());
        Assert.Equal("zone", recorded[0].Inputs.GetProperty("groupByFields").GetString());

        Assert.Equal("overlay.clip", recorded[1].ProcessId);
        Assert.Equal("run-42-2-clip", recorded[1].IdempotencyKey);
        Assert.Equal("honua-feature-stream:job-1/layer", recorded[1].Inputs.GetProperty("input").GetString());
        Assert.StartsWith("data:application/geo+json;base64,", recorded[1].Inputs.GetProperty("clip").GetString(), StringComparison.Ordinal);
    }

    private static void AssertDissolveAndPersistSteps(
        IReadOnlyList<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)> recorded)
    {
        Assert.Equal("analytics.buffer-aggregate-managed", recorded[2].ProcessId);
        Assert.Equal("run-42-3-dissolve", recorded[2].IdempotencyKey);
        Assert.Equal("honua-feature-stream:job-2/layer", recorded[2].Inputs.GetProperty("input").GetString());
        Assert.Equal("0", recorded[2].Inputs.GetProperty("distance").GetString());
        Assert.Equal("true", recorded[2].Inputs.GetProperty("dissolve").GetString());
        Assert.Equal("district", recorded[2].Inputs.GetProperty("groupByFields").GetString());

        Assert.Equal("sink.honua-layer", recorded[3].ProcessId);
        Assert.Equal("run-42-4-persist", recorded[3].IdempotencyKey);
        Assert.Equal("honua-feature-stream:job-3/layer", recorded[3].Inputs.GetProperty("input").GetString());
        Assert.Equal("published_parcels", recorded[3].Inputs.GetProperty("layer").GetString());
        Assert.Equal("3857", recorded[3].Inputs.GetProperty("targetSrid").GetString());
    }

    [Fact]
    public void Chain_RejectsConflictingCrsOrDuplicateIdempotencyConfiguration()
    {
        using var http = new HttpClient(new RecordingProcessesHandler((_, _) => JsonResponse(HttpStatusCode.OK, "{}")))
        {
            BaseAddress = new Uri("https://example.test")
        };
        var client = new HonuaProcessesClient(http);
        var input = HonuaLayerReference.FromGeoJson(SampleFeatureCollection, HonuaCrsReference.FromEpsg(4326));

        Assert.Throws<ArgumentException>(() => client.Chain(input, new HonuaGeoprocessingChainOptions
        {
            Crs = HonuaCrsReference.FromEpsg(3857)
        }));

        Assert.Throws<ArgumentException>(() => client.Chain(input, new HonuaGeoprocessingChainOptions
        {
            IdempotencyPrefix = "prefix",
            Execution = new HonuaGeoprocessingExecutionOptions { IdempotencyKey = "explicit" }
        }));
    }

    [Fact]
    public async Task Chain_PropagatesChainOptionsCrsToFirstStep_WhenInputHasNoCrs()
    {
        var recorded = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        using var http = new HttpClient(CreateChainHandler(recorded)) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaProcessesClient(http);
        var crs = HonuaCrsReference.FromEpsg(3857);

        var geoJsonInput = HonuaLayerReference.FromGeoJson(SampleFeatureCollection);
        await client
            .Chain(geoJsonInput, new HonuaGeoprocessingChainOptions { Crs = crs })
            .Buffer(100)
            .RunAsync();

        var catalogInput = HonuaLayerReference.FromCatalogLayer(9);
        await client
            .Chain(catalogInput, new HonuaGeoprocessingChainOptions { Crs = crs })
            .Buffer(100)
            .RunAsync();

        Assert.Equal("EPSG:3857", recorded[0].Inputs.GetProperty("sourceCrs").GetString());
        Assert.Equal("3857", recorded[1].Inputs.GetProperty("outSrid").GetString());
    }

    [Fact]
    public async Task Clip_And_ChainFirstStepClip_SerializeInlinePrimaryLayerAsInputDataUri()
    {
        var recorded = new List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)>();
        using var http = new HttpClient(CreateChainHandler(recorded)) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaProcessesClient(http);
        var primary = HonuaLayerReference.FromGeoJson(SampleFeatureCollection, HonuaCrsReference.FromEpsg(4326));
        var mask = HonuaLayerReference.FromGeoJson(SampleFeatureCollection);

        _ = await client.ClipAsync(primary, mask);
        _ = await client.Chain(primary).Clip(mask).RunAsync();

        Assert.Equal(2, recorded.Count);
        foreach (var call in recorded)
        {
            Assert.Equal("overlay.clip", call.ProcessId);
            Assert.StartsWith("data:application/geo+json;base64,", call.Inputs.GetProperty("input").GetString(), StringComparison.Ordinal);
            Assert.StartsWith("data:application/geo+json;base64,", call.Inputs.GetProperty("clip").GetString(), StringComparison.Ordinal);
            Assert.False(call.Inputs.TryGetProperty("inputGeoJson", out _));
            Assert.Equal("EPSG:4326", call.Inputs.GetProperty("sourceCrs").GetString());
        }
    }

    [Fact]
    public async Task Chain_FinalCustomStepReturningScalarMetrics_DoesNotFailLayerExtraction()
    {
        var handler = new RecordingProcessesHandler((request, _) =>
        {
            if (request.Method == HttpMethod.Post)
            {
                return JsonResponse(HttpStatusCode.Created, """{"jobID":"job-metrics","status":"successful"}""");
            }

            return JsonResponse(HttpStatusCode.OK, """{"areaSqm":42.5,"count":3}""");
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaProcessesClient(http);
        var input = HonuaLayerReference.FromArtifact("honua-feature-stream:parcels");

        var run = await client.Chain(input).Step("custom.area-summary").RunAsync();

        Assert.Single(run.Steps);
        Assert.Equal(42.5, run.Results.Outputs["areaSqm"].GetDouble());
        Assert.Equal(3, run.Results.Outputs["count"].GetInt32());
    }

    [Fact]
    public async Task FluentBinaryOverlays_IntersectUnionErase_SendExpectedProcessIdsAndKeys()
    {
        var calls = new List<(string ProcessId, JsonElement Inputs)>();
        var handler = new RecordingProcessesHandler((request, body) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (request.Method == HttpMethod.Post)
            {
                var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
                calls.Add((segments[^2], JsonElement.Parse(body!).GetProperty("inputs")));
                return JsonResponse(HttpStatusCode.Created, """{"jobID":"job-overlay","status":"successful"}""");
            }

            return JsonResponse(HttpStatusCode.OK, """{"output":{"href":"honua-feature-stream:job-overlay/out"}}""");
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://example.test") };
        var client = new HonuaProcessesClient(http);
        var left = HonuaLayerReference.FromArtifact("honua-feature-stream:left");
        var right = HonuaLayerReference.FromArtifact("honua-feature-stream:right");

        _ = await client.IntersectAsync(left, right);
        _ = await client.UnionAsync(left, right);
        _ = await client.EraseAsync(left, right);

        Assert.Equal("overlay.intersect", calls[0].ProcessId);
        Assert.Equal("honua-feature-stream:right", calls[0].Inputs.GetProperty("overlay").GetString());
        Assert.Equal("overlay.union", calls[1].ProcessId);
        Assert.Equal("honua-feature-stream:right", calls[1].Inputs.GetProperty("overlay").GetString());
        Assert.Equal("overlay.erase", calls[2].ProcessId);
        Assert.Equal("honua-feature-stream:right", calls[2].Inputs.GetProperty("erase").GetString());
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string json)
        => new(statusCode) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private sealed class RecordingProcessesHandler(
        Func<HttpRequestMessage, string?, HttpResponseMessage> responder) : HttpMessageHandler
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
