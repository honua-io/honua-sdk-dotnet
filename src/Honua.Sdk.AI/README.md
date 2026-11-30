# Honua.Sdk.AI

Opt-in, NativeAOT-compatible `Microsoft.Extensions.AI` (`AIFunction`) and Model Context Protocol (MCP) tool adapters with safety guardrails for Honua Server.

## Installation

```bash
dotnet add package Honua.Sdk.AI
```

## Quick start

```csharp
using Honua.Sdk.AI;
using Honua.Sdk.AI.Extensions;
using Honua.Sdk.AI.Safety;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddHonuaAI(options =>
{
    options.Policy = new HonuaAgentSafetyPolicy
    {
        AllowMutations = false,
        MaxFeatures = 250,
        AllowedOrigins = new HashSet<string> { "https://honua.example.com" },
    };
});

using var provider = services.BuildServiceProvider();
var toolkit = provider.GetRequiredService<HonuaAgentToolkit>();

// Plug directly into Microsoft.Extensions.AI ChatOptions.Tools or MCP servers
var aiFunctions = toolkit.GetAIFunctions();
var mcpTools = toolkit.ToMcpTools();
```

## Safety defaults

- Read-only by default (`AllowMutations = false`).
- Bounded feature/item caps (`MaxFeatures = 1000`) and response size caps (`MaxResponseBytes = 1 MiB`).
- Confirmation delegate or constant-time confirmation token required when mutations are enabled.
- SSRF and origin guards block private/loopback/metadata hosts, embedded credentials, and cleartext HTTP by default.
- Structured `HonuaToolResult` envelopes serialize `HonuaFailureReceipt` fields and never leak raw stack traces or credentials.
