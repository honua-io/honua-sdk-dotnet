// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net;
using System.Text;
using System.Text.Json;
using Honua.Sdk.Abstractions;
using Honua.Sdk.AI.Mcp;
using Microsoft.Extensions.AI;
using Xunit;

namespace Honua.Sdk.AI.Tests;

public sealed class HonuaMcpClientEdgeCaseTests
{
    [Fact]
    public async Task HttpErrors_ThrowHonuaMcpExceptionWithStatusAndFailureReceipt()
    {
        using var handler = new DelegateHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("""{"detail":"Invalid API key"}""", Encoding.UTF8, "application/problem+json"),
        }));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaMcpClient(http);

        var ex = await Assert.ThrowsAsync<HonuaMcpException>(() => client.ListToolsAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.Equal(HonuaFailureKind.Authentication, ex.FailureReceipt?.Kind);
    }

    [Fact]
    public async Task MalformedJsonAndMissingSseResponseEvent_ThrowHonuaMcpException()
    {
        using var badJsonHandler = new DelegateHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{not-json", Encoding.UTF8, "application/json"),
        }));
        using var badJsonHttp = new HttpClient(badJsonHandler) { BaseAddress = new Uri("https://honua.test") };
        await Assert.ThrowsAnyAsync<JsonException>(() => new HonuaMcpClient(badJsonHttp).ListToolsAsync());

        const string notificationsOnlySse =
            "event: message\ndata: {\"jsonrpc\":\"2.0\",\"method\":\"notifications/progress\",\"params\":{}}\n\n";
        using var emptySseHandler = new DelegateHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(notificationsOnlySse, Encoding.UTF8, "text/event-stream"),
        }));
        using var emptySseHttp = new HttpClient(emptySseHandler) { BaseAddress = new Uri("https://honua.test") };
        await Assert.ThrowsAsync<HonuaMcpException>(() => new HonuaMcpClient(emptySseHttp).ListToolsAsync());
    }

    [Fact]
    public async Task OversizedResponseBody_ThrowsHonuaMcpException()
    {
        var bigJson = "{\"jsonrpc\":\"2.0\",\"id\":1,\"result\":{\"tools\":[{\"name\":\"" + new string('x', 512) + "\"}]}}";
        using var handler = new DelegateHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(bigJson, Encoding.UTF8, "application/json"),
        }));
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaMcpClient(http, new HonuaMcpClientOptions { MaxResponseBytes = 128 });

        await Assert.ThrowsAsync<HonuaMcpException>(() => client.ListToolsAsync());
    }

    [Fact]
    public async Task CallToolErrorResultCursorPaginationAndNoOpTerminate_WorkCleanly()
    {
        var capturedBodies = new List<string>();
        var deleteCalled = false;
        using var handler = new DelegateHandler(async req =>
        {
            if (req.Method == HttpMethod.Delete)
            {
                deleteCalled = true;
                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            var body = await req.Content!.ReadAsStringAsync();
            capturedBodies.Add(body);
            using var doc = JsonDocument.Parse(body);
            var method = doc.RootElement.GetProperty("method").GetString();
            var id = doc.RootElement.GetProperty("id").GetInt64();
            var responseJson = method switch
            {
                "tools/call" => $$$"""{"jsonrpc":"2.0","id":{{{id}}},"result":{"content":[{"type":"text","text":"Layer missing"}],"isError":true}}""",
                "tools/list" => $$$"""{"jsonrpc":"2.0","id":{{{id}}},"result":{"tools":[],"nextCursor":"next-2"}}""",
                _ => $$$"""{"jsonrpc":"2.0","id":{{{id}}},"result":{"resources":[]}}""",
            };
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(responseJson, Encoding.UTF8, "application/json"),
            };
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaMcpClient(http);

        await client.TerminateSessionAsync();
        Assert.False(deleteCalled);

        var tools = await client.ListToolsAsync(cursor: "page-1");
        Assert.Equal("next-2", tools.NextCursor);
        Assert.Contains("\"cursor\":\"page-1\"", capturedBodies[0], StringComparison.Ordinal);

        await client.ListResourcesAsync(cursor: "res-1");
        Assert.Contains("\"cursor\":\"res-1\"", capturedBodies[1], StringComparison.Ordinal);

        var toolResult = await client.CallToolAsync("missing_tool");
        Assert.True(toolResult.IsError);
        Assert.Equal("Layer missing", Assert.Single(toolResult.Content).Text);
    }

    [Fact]
    public async Task AsAIFunctions_MarshalsPrimitiveArrayAndNullArguments()
    {
        string? capturedArgs = null;
        using var handler = new DelegateHandler(async req =>
        {
            var body = await req.Content!.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(body);
            var method = doc.RootElement.GetProperty("method").GetString();
            var id = doc.RootElement.GetProperty("id").GetInt64();
            if (method == "tools/list")
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        $$$"""{"jsonrpc":"2.0","id":{{{id}}},"result":{"tools":[{"name":"search","description":"Search features"}]}}""",
                        Encoding.UTF8,
                        "application/json"),
                };
            }

            capturedArgs = doc.RootElement.GetProperty("params").GetProperty("arguments").GetRawText();
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $$$"""{"jsonrpc":"2.0","id":{{{id}}},"result":{"content":[{"type":"text","text":"ok"}],"isError":false}}""",
                    Encoding.UTF8,
                    "application/json"),
            };
        });

        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaMcpClient(http);

        var functions = await client.AsAIFunctionsAsync();
        await functions[0].InvokeAsync(new AIFunctionArguments
        {
            ["limit"] = 10,
            ["active"] = true,
            ["empty"] = null,
            ["tags"] = new[] { "a", "b" },
        });

        Assert.NotNull(capturedArgs);
        using var parsed = JsonDocument.Parse(capturedArgs!);
        Assert.Equal(10, parsed.RootElement.GetProperty("limit").GetInt32());
        Assert.True(parsed.RootElement.GetProperty("active").GetBoolean());
        Assert.Equal(JsonValueKind.Null, parsed.RootElement.GetProperty("empty").ValueKind);
        Assert.Equal(2, parsed.RootElement.GetProperty("tags").GetArrayLength());
    }

    [Fact]
    public async Task CancellationAndArgumentValidation_ThrowExpectedExceptions()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var handler = new DelegateHandler((_, ct) =>
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        });
        using var http = new HttpClient(handler) { BaseAddress = new Uri("https://honua.test") };
        var client = new HonuaMcpClient(http);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => client.ListToolsAsync(cancellationToken: cts.Token));
        await Assert.ThrowsAsync<ArgumentException>(() => client.CallToolAsync(" "));
        await Assert.ThrowsAsync<ArgumentException>(() => client.ReadResourceAsync(""));
        Assert.Throws<ArgumentNullException>(() => new HonuaMcpClient(null!));
    }

    private sealed class DelegateHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _responder;

        public DelegateHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder)
            => _responder = (req, _) => responder(req);

        public DelegateHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
            => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => _responder(request, cancellationToken);
    }
}
