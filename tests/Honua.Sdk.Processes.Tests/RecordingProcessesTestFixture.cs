// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;

namespace Honua.Sdk.Processes.Tests;

internal static class RecordingProcessesTestFixture
{
    /// <summary>Answers like the pinned server: it knows its processes, refuses inputs they do not declare, and labels result layers with their coordinate system.</summary>
    internal static RecordingProcessesHandler CreateChainHandler(
        List<(string ProcessId, string? IdempotencyKey, JsonElement Inputs)> recorded,
        params string[] extraProcesses)
    {
        var processes = PinnedServerProcesses.All.Values.Concat(extraProcesses.Select(description => JsonElement.Parse(description)))
            .ToDictionary(process => process.GetProperty("id").GetString()!, StringComparer.Ordinal);
        var results = new Dictionary<string, string>(StringComparer.Ordinal);
        return new RecordingProcessesHandler((request, body) =>
        {
            var segments = request.RequestUri!.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            return segments[2..] switch
            {
                ["processes", var id] => Describe(id),
                ["processes", var id, "execution"] => Execute(id, request, JsonElement.Parse(body!).GetProperty("inputs")),
                ["jobs", var job, "results"] => JsonResponse(HttpStatusCode.OK, results[job]),
                _ => NotFound(request.RequestUri.AbsolutePath)
            };
        });

        HttpResponseMessage Describe(string id) => processes.TryGetValue(id, out var process)
            ? JsonResponse(HttpStatusCode.OK, process.GetRawText())
            : NotFound(id);

        HttpResponseMessage Execute(string id, HttpRequestMessage request, JsonElement inputs)
        {
            if (!processes.TryGetValue(id, out var process))
            {
                return NotFound(id);
            }

            if (ServerInputRules.Refuse(process, inputs) is { } refusal)
            {
                return Problem(HttpStatusCode.BadRequest, refusal);
            }

            request.Headers.TryGetValues("Idempotency-Key", out var keyValues);
            recorded.Add((id, keyValues?.FirstOrDefault(), inputs));
            var job = $"job-{recorded.Count}";
            var srids = ServerInputRules.LayerSrids(process, inputs).ToArray();
            if (!ServerInputRules.CanAlign(srids))
            {
                return JsonResponse(HttpStatusCode.Created,
                    $$"""{"jobID":"{{job}}","status":"failed","message":"The layers use coordinate systems {{string.Join(" and ", srids)}}, which cannot be aligned."}""");
            }

            results[job] = Result(process, job, srids.FirstOrDefault(4326));
            return JsonResponse(HttpStatusCode.Created, $$"""{"jobID":"{{job}}","status":"successful"}""");
        }
    }

    private static string Result(JsonElement process, string job, int srid)
    {
        var output = process.GetProperty("outputs").EnumerateObject().First();
        return output.Value.GetProperty("schema").TryGetProperty("contentMediaType", out var mediaType) && mediaType.GetString()!.StartsWith("image/", StringComparison.Ordinal)
            ? $$$"""{"{{{output.Name}}}":{"value":"SUkqAA==","mediaType":"image/tiff","encoding":"base64"}}"""
            : $$$"""
                {"{{{output.Name}}}":{"mediaType":"application/geo+json","value":{"type":"FeatureCollection",
                "honua:spatialReference":{"srid":{{{srid}}},"schemaVersion":"honua.feature-crs/v1","state":"known"},
                "features":[{"type":"Feature","geometry":null,"properties":{"job":"{{{job}}}"}}]} } }
                """;
    }

    /// <summary>The job whose result a layer input holds.</summary>
    internal static string? SourceJob(JsonElement layerInput) =>
        ServerInputRules.ReadLayer(layerInput)!.Value.GetProperty("features")[0].GetProperty("properties").GetProperty("job").GetString();

    /// <summary>The coordinate system the server reads a layer input in.</summary>
    internal static int SridOf(JsonElement layerInput) => ServerInputRules.SridOf(ServerInputRules.ReadLayer(layerInput)!.Value);

    private static HttpResponseMessage NotFound(string what) => Problem(HttpStatusCode.NotFound, $"{what} was not found.");

    private static HttpResponseMessage Problem(HttpStatusCode status, string detail) =>
        JsonResponse(status, JsonSerializer.Serialize(new { title = status.ToString(), status = (int)status, detail }));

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
