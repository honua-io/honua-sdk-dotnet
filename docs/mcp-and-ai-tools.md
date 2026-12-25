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
  `Microsoft.Extensions.AI.AIFunction` instances without reflection, guarded by the same
  `HonuaAgentSafetyPolicy` as the SDK's own tools.
- `WithSafetyPolicy`: applies that policy to any `AIFunction`, whichever client supplied it.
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
    options.AccessTokenProvider = tokenProvider;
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
`AIFunction` whose `JsonSchema`, `Name`, and `Description` match the server's tool definition. The
functions are read-only by default:

```csharp
using Microsoft.Extensions.AI;
using Honua.Sdk.AI.Mcp;

var aiFunctions = await mcpClient.AsAIFunctionsAsync(cancellationToken: cancellationToken);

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

### Read-only and write tools

Each function's `AdditionalProperties` hold the server's `readOnlyHint` and `destructiveHint`, so the
host can show them before a call. Only a tool with `readOnlyHint: true` counts as a read; a tool without
hints counts as a write. A write tool runs only when the policy allows it and the approval handler says
yes. The handler sees every argument; the value of a credential shows as `[REDACTED]`. Any other call
raises `HonuaAgentSafetyViolation` and sends nothing to the server.

```csharp
using Honua.Sdk.AI.Safety;

var policy = new HonuaAgentSafetyPolicy
{
    AllowMutations = true,
    // Replace with your host's approval prompt.
    ConfirmationHandler = (request, ct) => ValueTask.FromResult(false),
};
var aiFunctions = await mcpClient.AsAIFunctionsAsync(policy, cancellationToken);
```

Arguments are checked against the tool's `inputSchema` before the call. An argument that is unknown,
missing or of the wrong type raises `HonuaAgentSafetyViolation` with the code `InvalidArgument`; the message
names it and lists the valid arguments. When the policy lowers a limit, the result says so in
`_meta.truncated` and `_meta.appliedLimit`.

`honua_admin_diagnostics` returns two lists. When either is cut, `metadata.appliedLimits` holds the limit of each
cut list: `findings` and `recentErrors`.

The hints come from the server. For a server you do not control, list the tools you accept in
`AllowedTools`. To guard functions from another MCP client or your own code, wrap each one:

```csharp
AIFunction guarded = anyFunction.WithSafetyPolicy(policy);
```

## Local SDK Tools with Safety Guardrails (`AddHonuaAI`)

When your .NET process already hosts local Honua SDK clients, register `AddHonuaAI` to expose them
through `HonuaAgentToolkit` with read-only defaults:

```csharp
using Honua.Sdk.AI.Extensions;
using Honua.Sdk.AI.Safety;

builder.Services.AddHonuaAI(options =>
{
    options.Policy = new HonuaAgentSafetyPolicy { MaxFeatures = 100 };
});
```

The toolkit lists a tool only when a registered client can serve it. With no Honua client the list is
empty: `toolkit.ListTools().EmptyReason` says why, and `Omitted` gives the reason for each tool left out.

To give a model the local tools and those of an MCP server, combine them. Each name occurs once, and the
local tool wins:

```csharp
var bridged = await mcpClient.AsAIFunctionsAsync(cancellationToken: cancellationToken);
var chatOptions = new ChatOptions { Tools = [.. toolkit.GetAIFunctions(bridged)] };
```

Before a tool runs, the policy validates the origin of the client that serves it. Each client registered
with an `AddHonua*` method carries its own origin, so separate HTTP and gRPC addresses need no extra
settings. For a local server, permit private addresses:

```csharp
builder.Services.AddHonuaAI(options =>
{
    options.Policy = new HonuaAgentSafetyPolicy { AllowPrivateNetworks = true };
});
```

`TargetOrigin` is only for clients you build by hand; it never replaces the origin of a registered client.

The policy checks the addresses a host name resolves to before the call. To check them again on every
new connection, use the policy's handler for the clients the agent shares. It connects directly, without
a proxy:

```csharp
using Honua.Sdk;

var policy = new HonuaAgentSafetyPolicy { MaxFeatures = 100 };
builder.Services.AddHonua(options =>
{
    options.BaseAddress = new Uri("https://honua.example.com");
    options.PrimaryHttpMessageHandlerFactory = policy.CreateHttpHandler;
});
builder.Services.AddHonuaAI(options => options.Policy = policy);
```

## Runnable Sample

Run the self-contained MCP + `AsAIFunctionsAsync` walkthrough in
[examples/AdminOpsAndMcpConsole](https://github.com/honua-io/honua-sdk-dotnet/tree/trunk/examples/AdminOpsAndMcpConsole):

```bash
dotnet run --project examples/AdminOpsAndMcpConsole/AdminOpsAndMcpConsole.csproj
```
