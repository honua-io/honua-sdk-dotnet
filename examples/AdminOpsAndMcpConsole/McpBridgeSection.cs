// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.AI.Mcp;
using Microsoft.Extensions.AI;

namespace AdminOpsAndMcpConsole;

internal static class McpBridgeSection
{
    public static async Task<(int AdaptedFunctions, int FeatureCount)> RunAsync(
        TextWriter output,
        CancellationToken cancellationToken)
    {
        using var http = new HttpClient(new AsyncMockHandler(HandleMcpRequestAsync))
        {
            BaseAddress = new Uri("https://honua.example"),
        };
        IHonuaMcpClient client = new HonuaMcpClient(http);

        var init = await client.InitializeAsync(cancellationToken: cancellationToken);
        var resources = await client.ListResourcesAsync(cancellationToken: cancellationToken);
        var resource = await client.ReadResourceAsync(resources.Resources[0].Uri, cancellationToken);

        var aiFunctions = await client.AsAIFunctionsAsync(cancellationToken: cancellationToken);
        var aiResult = await aiFunctions[0].InvokeAsync(
            new AIFunctionArguments { ["collection"] = "parcels" },
            cancellationToken);
        var count = ((JsonElement)aiResult!).GetProperty("structuredContent").GetProperty("count").GetInt32();

        await client.TerminateSessionAsync(cancellationToken);

        await output.WriteLineAsync(
            $"[MCP + Extensions.AI] server={init.ServerInfo?.Name} session={init.SessionId} resourceChars={resource.Contents[0].Text?.Length} aiFunctions={aiFunctions.Count} invokedCount={count}",
            cancellationToken);

        return (aiFunctions.Count, count);
    }

    private static async Task<HttpResponseMessage> HandleMcpRequestAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.Method == HttpMethod.Delete)
        {
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        var body = await request.Content!.ReadAsStringAsync(cancellationToken);
        using var doc = JsonDocument.Parse(body);
        var method = doc.RootElement.GetProperty("method").GetString();
        return BuildMcpResponse(method);
    }

    private static HttpResponseMessage BuildMcpResponse(string? method)
    {
        if (method == "initialize")
        {
            var resp = JsonResponse("""{"jsonrpc":"2.0","id":1,"result":{"protocolVersion":"2025-06-18","serverInfo":{"name":"honua-mcp","version":"1.0.0"},"capabilities":{"tools":{},"resources":{}}}}""");
            resp.Headers.Add("Mcp-Session-Id", "sess-42");
            return resp;
        }

        return method switch
        {
            "notifications/initialized" => new HttpResponseMessage(HttpStatusCode.Accepted),
            "tools/list" => JsonResponse("""{"jsonrpc":"2.0","id":2,"result":{"tools":[{"name":"query_features","description":"Query spatial features","annotations":{"readOnlyHint":true},"inputSchema":{"type":"object","properties":{"collection":{"type":"string"}}}}]}}"""),
            "tools/call" => JsonResponse("""{"jsonrpc":"2.0","id":3,"result":{"content":[{"type":"text","text":"5 features"}],"structuredContent":{"count":5},"isError":false}}"""),
            "resources/list" => JsonResponse("""{"jsonrpc":"2.0","id":4,"result":{"resources":[{"uri":"honua://layers/parcels","name":"Parcels","mimeType":"application/json"}]}}"""),
            _ => JsonResponse("""{"jsonrpc":"2.0","id":5,"result":{"contents":[{"uri":"honua://layers/parcels","mimeType":"application/json","text":"{\"layer\":\"parcels\"}"}]}}"""),
        };
    }

    private static HttpResponseMessage JsonResponse(string json)
        => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    internal sealed class AsyncMockHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request, cancellationToken);
    }
}
