---
type: guide
title: "Connect to MCP servers and adapt tools for Microsoft.Extensions.AI"
description: "Consume Streamable-HTTP MCP servers with IHonuaMcpClient and bridge discovered remote tools into Microsoft.Extensions.AI AIFunction instances with AsAIFunctionsAsync."
tags: [ai, mcp, microsoft-extensions-ai, tools]
---
# MCP Client and Microsoft.Extensions.AI Bridge

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes.

`Honua.Sdk.AI` is an opt-in, NativeAOT- and trim-safe package that integrates Honua geospatial
capabilities with `Microsoft.Extensions.AI` and the Model Context Protocol (MCP):

- `IHonuaMcpClient` (`HonuaMcpClient`): Streamable-HTTP JSON-RPC 2.0 client for consuming MCP
  servers (including Honua Server `/mcp` and external MCP endpoints), supporting session negotiation
  (`Mcp-Session-Id`), interleaved Server-Sent Events (SSE) notifications, tool calls, and resource
  reads.
- `HonuaMcpAIFunctionExtensions.AsAIFunctionsAsync` / `ToAIFunction`: adapts remote MCP tools into
  `Microsoft.Extensions.AI.AIFunction` instances without reflection so any `IChatClient` can invoke
  them directly.
- `HonuaAgentToolkit` + `HonuaAgentSafetyPolicy`: exposes local SDK clients as read-only-by-default
  `AIFunction` tools with explicit write allowlists and bounded query limits.

## Install and Register

```bash
dotnet add package Honua.Sdk.AI
```

```csharp
using Honua.Sdk.AI.Extensions;
using Honua.Sdk.AI.Mcp;

builder.Services.AddHonuaMcpClient(options =>
{
    options.BaseAddress = new Uri("https://your-honua-server.example");
    options.BearerTokenProvider = ct => tokenProvider.GetAccessTokenAsync(ct);
});
```

## Initialize Session, Call Tools, and Read Resources

`InitializeAsync` negotiates the MCP protocol version and `Mcp-Session-Id`, sends
`notifications/initialized`, and tracks the session automatically across subsequent calls until
`TerminateSessionAsync` issues an HTTP `DELETE`.

```csharp
using System.Text.Json;
using Honua.Sdk.AI.Mcp;

var init = await mcpClient.InitializeAsync(cancellationToken: cancellationToken);
Console.WriteLine($"Connected to {init.ServerInfo?.Name} (session={init.SessionId})");

var tools = await mcpClient.ListToolsAsync(cancellationToken: cancellationToken);
foreach (var tool in tools.Tools)
{
    Console.WriteLine($"Tool: {tool.Name} - {tool.Description}");
}

using var argsDoc = JsonDocument.Parse("""{"collection":"parcels"}""");
var result = await mcpClient.CallToolAsync("query_features", argsDoc.RootElement, cancellationToken);
Console.WriteLine($"Tool result error={result.IsError}: {result.StructuredContent}");

var resources = await mcpClient.ListResourcesAsync(cancellationToken: cancellationToken);
if (resources.Resources.Count > 0)
{
    var resource = await mcpClient.ReadResourceAsync(resources.Resources[0].Uri, cancellationToken);
    Console.WriteLine($"Resource text: {resource.Contents[0].Text}");
}

await mcpClient.TerminateSessionAsync(cancellationToken);
```

JSON-RPC protocol errors throw `HonuaMcpException` carrying `JsonRpcErrorCode` and the server error
message.

## Bridge MCP Tools into `Microsoft.Extensions.AI` (`AsAIFunctionsAsync`)

Call `AsAIFunctionsAsync` to page through every remote MCP tool and wrap each tool in an AOT-safe
`AIFunction` whose `JsonSchema`, `Name`, and `Description` match the server's tool definition:

```csharp
using Microsoft.Extensions.AI;
using Honua.Sdk.AI.Mcp;

var aiFunctions = await mcpClient.AsAIFunctionsAsync(cancellationToken);

// Pass directly into ChatOptions.Tools for any IChatClient implementation:
var chatOptions = new ChatOptions
{
    Tools = [.. aiFunctions],
};

// Or invoke an adapted AIFunction directly:
var output = await aiFunctions[0].InvokeAsync(
    new AIFunctionArguments { ["collection"] = "parcels" },
    cancellationToken);
```

To expose a single selected tool rather than every tool on the server, call
`mcpClient.ToAIFunction(toolDefinition)`.

## Local SDK Tools with Safety Guardrails (`AddHonuaAI`)

When your .NET process already hosts local Honua SDK clients, register `AddHonuaAI` to expose them
through `HonuaAgentToolkit` with read-only defaults:

```csharp
using Honua.Sdk.AI.Extensions;

builder.Services.AddHonuaAI(policy =>
{
    policy.AllowWrites = false;
    policy.MaxQueryLimit = 100;
});
```

## Runnable Sample

Run the self-contained MCP + `AsAIFunctionsAsync` walkthrough in
[examples/AdminOpsAndMcpConsole](https://github.com/honua-io/honua-sdk-dotnet/tree/trunk/examples/AdminOpsAndMcpConsole):

```bash
dotnet run --project examples/AdminOpsAndMcpConsole/AdminOpsAndMcpConsole.csproj
```
