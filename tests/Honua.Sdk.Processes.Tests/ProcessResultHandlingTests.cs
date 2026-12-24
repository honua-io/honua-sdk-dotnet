// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Reflection;
using System.Net.Http.Headers;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Processes.Exceptions;
using Honua.Sdk.Processes.Models;
using static Honua.Sdk.Processes.Tests.RecordingProcessesTestFixture;

namespace Honua.Sdk.Processes.Tests;

public sealed class ProcessResultHandlingTests : IDisposable
{
    private readonly List<HttpClient> _httpClients = [];

    private static readonly HonuaLayerReference Inline = HonuaLayerReference.FromGeoJson("""{"type":"FeatureCollection","features":[]}""");

    [Theory]
    [InlineData("""{"summary":"Buffered 3 parcels.","layer":{"value":{"type":"FeatureCollection","features":[]}}}""")]
    [InlineData("""{"report":"https://honua.test/report.html","layer":{"href":"honua-feature-stream:v2;x","type":"application/geo+json"}}""")]
    [InlineData("""{"image":{"value":"SUkqAA==","mediaType":"image/tiff"},"preview":{"href":"https://honua.test/a.png","type":"image/png"},"layer":{"type":"FeatureCollection","features":[]}}""")]
    public void LayerOfAResult_IsTheFirstOutputThatIsOne(string document)
    {
        var results = new HonuaProcessResults { Outputs = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(document)! };

        var layer = HonuaLayerReference.FromResult(results);

        Assert.Equal(HonuaLayerReference.FromResult(results, "layer"), layer);
    }

    [Fact]
    public async Task ChainStepWithoutALayerResult_StopsTheChainAndKeepsTheFinishedStep()
    {
        var submitted = 0;
        var client = Client(request => request.Method == HttpMethod.Post
            ? JsonResponse(HttpStatusCode.Created, $$"""{"jobID":"job-{{++submitted}}","status":"successful"}""")
            : JsonResponse(HttpStatusCode.OK, """{"summary":"Nothing to do."}"""));

        var error = await Assert.ThrowsAsync<HonuaProcessesException>(() => client.Chain(Inline).Buffer(5).Summarize().RunAsync());

        Assert.Equal(1, submitted);
        Assert.Equal("job-1", Assert.Single(error.CompletedSteps).Job.JobId);
    }

    [Fact]
    public async Task FailedChain_KeepsItsFinishedStepsAndTheFailedJob()
    {
        var submitted = 0;
        var client = Client(request => request.Method == HttpMethod.Post
            ? JsonResponse(HttpStatusCode.Created, ++submitted == 1
                ? """{"jobID":"job-1","status":"successful"}"""
                : """{"jobID":"job-2","status":"failed","message":"No."}""")
            : JsonResponse(HttpStatusCode.OK, """{"out":{"type":"FeatureCollection","features":[]}}"""));

        var error = await Assert.ThrowsAsync<HonuaProcessesException>(() => client.Chain(Inline).Buffer(5).Summarize().RunAsync());

        Assert.Equal("job-2", error.JobId);
        Assert.Equal("job-1", Assert.Single(error.CompletedSteps).Job.JobId);
    }

    [Fact]
    public async Task ConnectionLostBetweenSteps_KeepsTheFinishedStepAndTheCause()
    {
        var submitted = 0;
        var client = Client(request => request.Method != HttpMethod.Post
            ? JsonResponse(HttpStatusCode.OK, """{"out":{"type":"FeatureCollection","features":[]}}""")
            : ++submitted == 1
                ? JsonResponse(HttpStatusCode.Created, """{"jobID":"job-1","status":"successful"}""")
                : throw new HttpRequestException("reset"));

        var error = await Assert.ThrowsAsync<HonuaProcessesException>(() => client.Chain(Inline).Buffer(5).Summarize().RunAsync());

        Assert.Equal(HonuaFailureKind.Transport, error.FailureKind);
        Assert.Equal("job-1", Assert.Single(error.CompletedSteps).Job.JobId);
    }

    [Fact]
    public async Task CanceledChain_KeepsItsFinishedSteps()
    {
        using var cancellation = new CancellationTokenSource();
        var submitted = 0;
        var client = Client(request =>
        {
            if (request.Method != HttpMethod.Post)
            {
                return JsonResponse(HttpStatusCode.OK, """{"out":{"type":"FeatureCollection","features":[]}}""");
            }

            if (++submitted == 2)
            {
                cancellation.Cancel();
                cancellation.Token.ThrowIfCancellationRequested();
            }

            return JsonResponse(HttpStatusCode.Created, """{"jobID":"job-1","status":"successful"}""");
        });

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.Chain(Inline).Buffer(5).Summarize().RunAsync(cancellation.Token));

        var canceled = Assert.IsType<HonuaChainCanceledException>(error);
        Assert.Equal("job-1", Assert.Single(canceled.CompletedSteps).Job.JobId);
        Assert.Equal(cancellation.Token, canceled.CancellationToken);
    }

    [Fact]
    public async Task ClientWithoutRawResults_NamesTheFinishedJob()
    {
        var client = DispatchProxy.Create<IHonuaProcessesClient, ClientWithoutRawResults>();
        ((ClientWithoutRawResults)client).Inner = Client(static _ =>
            JsonResponse(HttpStatusCode.Created, """{"jobID":"job-1","status":"successful"}"""));

        var error = await Assert.ThrowsAsync<HonuaProcessesException>(() => client.SummarizeAsync(
            Inline, new HonuaSummarizeOptions { Execution = new HonuaGeoprocessingExecutionOptions { ResponseMode = "raw" } }));

        Assert.Equal("job-1", error.JobId);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "{}")]
    [InlineData(HttpStatusCode.OK, "not json")]
    public async Task ErrorWhileReadingResults_NamesTheJob(HttpStatusCode status, string body)
    {
        var client = Client(request => request.Method == HttpMethod.Post
            ? JsonResponse(HttpStatusCode.Created, """{"jobID":"job-1","status":"successful"}""")
            : JsonResponse(status, body));

        Assert.Equal("job-1", (await Assert.ThrowsAsync<HonuaProcessesException>(() => client.SummarizeAsync(Inline))).JobId);
        Assert.Equal("job-7", (await Assert.ThrowsAsync<HonuaProcessesException>(() => client.GetJobResultsAsync("job-7"))).JobId);
        Assert.Equal("job-7", (await Assert.ThrowsAsync<HonuaProcessesException>(() => client.GetJobAsync("job-7"))).JobId);
    }

    [Fact]
    public async Task ConnectionLostWhileReadingResults_NamesTheJob()
    {
        var client = Client(request => request.Method == HttpMethod.Post
            ? JsonResponse(HttpStatusCode.Created, """{"jobID":"job-1","status":"successful"}""")
            : throw new HttpRequestException("reset"));

        var error = await Assert.ThrowsAsync<HonuaProcessesException>(() => client.SummarizeAsync(Inline));

        Assert.Equal("job-1", error.JobId);
        Assert.Equal(HonuaFailureKind.Transport, error.FailureKind);
        Assert.Equal("job-7", (await Assert.ThrowsAsync<HonuaProcessesException>(() => client.GetRawJobResultsAsync("job-7"))).JobId);
    }

    [Fact]
    public async Task RawResponseMode_ReturnsABinaryResult()
    {
        byte[] tiff = [0x49, 0x49, 0x2A, 0x00, 0xFF];
        var client = Client(request => request.Method == HttpMethod.Post
            ? JsonResponse(HttpStatusCode.Created, """{"jobID":"job-1","status":"successful"}""")
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(tiff) { Headers = { ContentType = new MediaTypeHeaderValue("image/tiff") } }
            });

        var results = await client.SlopeAsync(HonuaRasterReference.FromCatalogLayer(1), new HonuaSlopeOptions { Execution = Raw });

        var output = Assert.Single(results.Outputs).Value;
        Assert.Equal(tiff, output.GetProperty("value").GetBytesFromBase64());
        Assert.Equal("image/tiff", output.GetProperty("mediaType").GetString());
        Assert.Equal("base64", output.GetProperty("encoding").GetString());
    }

    [Fact]
    public async Task RawResponseMode_FeedsAFeatureCollectionToTheNextStep()
    {
        var bodies = new List<string>();
        var client = Client((request, body) =>
        {
            if (request.Method == HttpMethod.Post)
            {
                bodies.Add(body!);
                return JsonResponse(HttpStatusCode.Created, """{"jobID":"job-1","status":"successful"}""");
            }

            return JsonResponse(HttpStatusCode.OK, """{"type":"FeatureCollection","features":[]}""");
        });

        await client.Chain(Inline, new HonuaGeoprocessingChainOptions { Execution = Raw }).Buffer(5).Summarize().RunAsync();

        Assert.Equal(2, bodies.Count);
        Assert.All(bodies, body => Assert.Contains("\"response\":\"raw\"", body, StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnknownResponseMode_IsRefusedBeforeSubmission()
        => await Assert.ThrowsAsync<ArgumentException>(() => CreateThrowingClient().SummarizeAsync(
            Inline, new HonuaSummarizeOptions { Execution = new HonuaGeoprocessingExecutionOptions { ResponseMode = "binary" } }));

    [Fact]
    public async Task BufferDistance_MustBeGivenOnceAndNotBeNegative()
    {
        var client = CreateThrowingClient();

        await Assert.ThrowsAsync<ArgumentException>(() => client.BufferAsync(Inline, new HonuaBufferOptions()));
        Assert.Throws<ArgumentException>(() => client.Chain(Inline).Buffer(5, new HonuaBufferOptions { Distance = 6 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => client.Chain(Inline).Buffer(-5));
        _ = client.Chain(Inline).Buffer(5, new HonuaBufferOptions { Distance = 5 });
        _ = client.Chain(Inline).Buffer(5, new HonuaBufferOptions { Unit = "feet" });
    }

    [Fact]
    public async Task ListProcessesAsync_ReadsTheRequestedPage()
    {
        string? query = null;
        var client = Client(request =>
        {
            query = request.RequestUri!.PathAndQuery;
            return JsonResponse(HttpStatusCode.OK, """{"processes":[]}""");
        });

        await client.ListProcessesAsync(limit: 50, offset: 100);

        Assert.Equal("/ogc/processes/processes?limit=50&offset=100", query);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ListProcessesAsync(0));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => client.ListProcessesAsync(1, -1));
    }

    private static HonuaGeoprocessingExecutionOptions Raw { get; } = new() { ResponseMode = "raw" };

    private HonuaProcessesClient Client(Func<HttpRequestMessage, HttpResponseMessage> answer) => Client((request, _) => answer(request));

    private HonuaProcessesClient Client(Func<HttpRequestMessage, string?, HttpResponseMessage> answer)
    {
        _httpClients.Add(new HttpClient(new RecordingProcessesHandler(answer)) { BaseAddress = new Uri("https://example.test") });
        return new HonuaProcessesClient(_httpClients[^1]);
    }

    public void Dispose() => _httpClients.ForEach(static http => http.Dispose());

    public class ClientWithoutRawResults : DispatchProxy
    {
        public IHonuaProcessesClient? Inner { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.Name == nameof(IHonuaProcessesClient.GetRawJobResultsAsync)
                ? throw new NotSupportedException("no raw results")
                : targetMethod.Invoke(Inner, args);
    }
}
