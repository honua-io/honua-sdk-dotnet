// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.AI.Extensions;
using Honua.Sdk.AI.Mcp;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaMcpClientTests
{
    [Fact]
    public async Task McpClient_InitializeListAndCallToolsAndTerminateSession()
    {
        var tracker = new McpCallTracker();
        using var handler = CreateMockMcpHandler(tracker);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaMcpClient(http);

        var init = await client.InitializeAsync();
        Assert.Equal("2025-06-18", init.ProtocolVersion);
        Assert.Equal("honua-mcp", init.ServerInfo?.Name);
        Assert.Equal("sess-42", init.SessionId);
        Assert.Equal("sess-42", client.SessionId);

        var tools = await client.ListToolsAsync();
        Assert.Single(tools.Tools);
        Assert.Equal("query_features", tools.Tools[0].Name);

        using var argDoc = JsonDocument.Parse("""{"collection":"parcels"}""");
        var callResult = await client.CallToolAsync("query_features", argDoc.RootElement);
        Assert.False(callResult.IsError);
        Assert.Equal(5, callResult.StructuredContent!.Value.GetProperty("count").GetInt32());

        await client.TerminateSessionAsync();
        Assert.True(tracker.Terminated);
        Assert.Null(client.SessionId);
        Assert.Equal("initialize", tracker.Methods[0]);
        Assert.Equal("notifications/initialized", tracker.Methods[1]);
        Assert.All(tracker.Sessions.Skip(1), s => Assert.Equal("sess-42", s));
    }

    [Fact]
    public async Task McpClient_ListsReadsResourcesAndAdaptsToolsToAIFunctions()
    {
        var tracker = new McpCallTracker();
        using var handler = CreateMockMcpHandler(tracker);
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaMcpClient(http);

        var resources = await client.ListResourcesAsync();
        Assert.Single(resources.Resources);
        Assert.Equal("honua://layers/parcels", resources.Resources[0].Uri);

        var resource = await client.ReadResourceAsync("honua://layers/parcels");
        Assert.Single(resource.Contents);
        Assert.Equal("{\"id\":1}", resource.Contents[0].Text);

        var aiFunctions = await client.AsAIFunctionsAsync();
        Assert.Single(aiFunctions);
        var aiOutput = await aiFunctions[0].InvokeAsync(new AIFunctionArguments { ["collection"] = "parcels" });
        var aiJson = Assert.IsType<JsonElement>(aiOutput);
        Assert.Equal(5, aiJson.GetProperty("structuredContent").GetProperty("count").GetInt32());
    }

    [Fact]
    public async Task McpClient_SkipsInterleavedSseNotificationsBeforeJsonRpcResponse()
    {
        const string interleavedSse =
            "event: message\ndata: {\"jsonrpc\":\"2.0\",\"method\":\"notifications/progress\",\"params\":{\"progress\":50}}\n\n" +
            "event: message\ndata: {\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{\"tools\":[{\"name\":\"list_layers\",\"description\":\"List layers\"}]}}\n\n";

        using var handler = new McpTestHttpHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(interleavedSse, Encoding.UTF8, "text/event-stream"),
        }));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaMcpClient(http);

        var tools = await client.ListToolsAsync();
        Assert.Single(tools.Tools);
        Assert.Equal("list_layers", tools.Tools[0].Name);
    }

    [Fact]
    public async Task McpClient_ThrowsHonuaMcpExceptionOnJsonRpcError()
    {
        using var handler = new McpTestHttpHandler(_ => Task.FromResult(
            JsonResponse("""{"jsonrpc":"2.0","id":1,"error":{"code":-32602,"message":"Invalid params"}}""")));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaMcpClient(http);

        var ex = await Assert.ThrowsAsync<HonuaMcpException>(() => client.CallToolAsync("bad_tool"));
        Assert.Equal(-32602, ex.JsonRpcErrorCode);
        Assert.Equal("Invalid params", ex.Message);
    }

    [Fact]
    public void AddHonuaMcpClient_ResolvesClientAndValidatesOptions()
    {
        var services = new ServiceCollection();
        services.AddHonuaMcpClient(o => o.BaseAddress = new Uri("https://honua.test"));

        using var provider = services.BuildServiceProvider();
        Assert.NotNull(provider.GetRequiredService<IHonuaMcpClient>());

        var invalid = new ServiceCollection();
        Assert.Throws<HonuaConfigurationException>(() => invalid.AddHonuaMcpClient(_ => { }));
    }

    private static McpTestHttpHandler CreateMockMcpHandler(McpCallTracker tracker) => new(async req =>
    {
        var sessionHeader = req.Headers.TryGetValues("Mcp-Session-Id", out var vals) ? vals.FirstOrDefault() : null;
        tracker.Sessions.Add(sessionHeader);
        if (req.Method == HttpMethod.Delete)
        {
            tracker.Terminated = sessionHeader == "sess-42";
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        var body = await req.Content!.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var method = doc.RootElement.GetProperty("method").GetString()!;
        tracker.Methods.Add(method);
        return BuildMockMcpResponse(method, doc.RootElement.TryGetProperty("id", out var id) ? id.GetInt64() : 0);
    });

    private static HttpResponseMessage BuildMockMcpResponse(string method, long id) => method switch
    {
        "initialize" => WithSession(
            JsonResponse(AnswerTo(id, """{"jsonrpc":"2.0","id":0,"result":{"protocolVersion":"2025-06-18","serverInfo":{"name":"honua-mcp","version":"1.0.0"},"capabilities":{"tools":{},"resources":{}}}}""")),
            "sess-42"),
        "notifications/initialized" => new HttpResponseMessage(HttpStatusCode.Accepted),
        "tools/list" => SseResponse(AnswerTo(id, """{"jsonrpc":"2.0","id":0,"result":{"tools":[{"name":"query_features","description":"Query spatial features","annotations":{"readOnlyHint":true},"inputSchema":{"type":"object","properties":{"collection":{"type":"string"}}}}]}}""")),
        "tools/call" => JsonResponse(AnswerTo(id, """{"jsonrpc":"2.0","id":0,"result":{"content":[{"type":"text","text":"{\"count\":5}"}],"structuredContent":{"count":5},"isError":false}}""")),
        "resources/list" => JsonResponse(AnswerTo(id, """{"jsonrpc":"2.0","id":0,"result":{"resources":[{"uri":"honua://layers/parcels","name":"parcels","mimeType":"application/json"}]}}""")),
        "resources/read" => JsonResponse(AnswerTo(id, """{"jsonrpc":"2.0","id":0,"result":{"contents":[{"uri":"honua://layers/parcels","mimeType":"application/json","text":"{\"id\":1}"}]}}""")),
        _ => JsonResponse(AnswerTo(id, """{"jsonrpc":"2.0","id":0,"error":{"code":-32601,"message":"Method not found"}}""")),
    };

    private static string AnswerTo(long id, string answer) => answer.Replace("\"id\":0", $"\"id\":{id}", StringComparison.Ordinal);

    private static HttpResponseMessage WithSession(HttpResponseMessage response, string sessionId)
    {
        response.Headers.TryAddWithoutValidation("Mcp-Session-Id", sessionId);
        return response;
    }

    private static HttpResponseMessage JsonResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json"),
    };

    private static HttpResponseMessage SseResponse(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent($"event: message\ndata: {json}\n\n", Encoding.UTF8, "text/event-stream"),
    };

    private sealed class McpCallTracker
    {
        public List<string> Methods { get; } = [];
        public List<string?> Sessions { get; } = [];
        public bool Terminated { get; set; }
    }
}
