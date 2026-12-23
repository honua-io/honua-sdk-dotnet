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
- MCP tools bridged with `AsAIFunctionsAsync` or `ToAIFunction`, and any `AIFunction` wrapped with `WithSafetyPolicy`, follow the same policy, including result sanitization; a tool without a read-only hint counts as a write.
- Confirmation delegate or constant-time confirmation token required when mutations are enabled.
- Every tool call validates the origin of the client that serves it. Clients registered with an `AddHonua*` method carry their own origin; set `TargetOrigin` only for clients you build by hand. A client with no known origin sends no request.
- SSRF and origin guards block private, loopback, metadata, RFC 6890 reserved IPv4/IPv6 ranges, embedded credentials, and cleartext HTTP by default. Host names are resolved and their addresses checked too; `HostAddressResolver` replaces the system resolver. A name that the system cannot resolve is left for the client to report.
- `policy.CreateHttpHandler()` returns a primary handler that follows no redirects and checks each address as it connects, without a proxy. Give it to hand-built clients, or to registered ones through `PrimaryHttpMessageHandlerFactory`.
- Recursive JSON and error sanitization strips sensitive keys and scrubs embedded credentials (`?token=`, `Bearer`, `Basic`, `scheme://user:pass@host`) from string values.
- Structured `HonuaToolResult` envelopes serialize `HonuaFailureReceipt` fields and never leak raw stack traces or credentials.
