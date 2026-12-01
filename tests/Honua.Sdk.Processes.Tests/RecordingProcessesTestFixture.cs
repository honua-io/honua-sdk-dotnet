// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;

namespace Honua.Sdk.Processes.Tests;

internal static class RecordingProcessesTestFixture
{
    internal static RecordingProcessesHandler CreateChainHandler(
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

    internal static HttpResponseMessage JsonResponse(HttpStatusCode statusCode, string json)
        => new(statusCode) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    internal static HonuaProcessesClient CreateRecordingClient(
        List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)> calls)
        => new(new HttpClient(CreateChainHandler(calls)) { BaseAddress = new Uri("https://example.test") });

    internal static HonuaProcessesClient CreateThrowingClient()
    {
        var handler = new RecordingProcessesHandler((_, _) => throw new InvalidOperationException("HTTP call must not be made."));
        return new HonuaProcessesClient(new HttpClient(handler) { BaseAddress = new Uri("https://example.test") });
    }

    internal sealed class RecordingProcessesHandler(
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
