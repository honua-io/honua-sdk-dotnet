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
- MCP tools bridged with `AsAIFunctionsAsync` or `ToAIFunction`, and any `AIFunction` wrapped with `WithSafetyPolicy`, follow the same policy; a tool without a read-only hint counts as a write.
- Confirmation delegate or constant-time confirmation token required when mutations are enabled.
- Fail-closed origin validation: `TargetOrigin` is required (inferred automatically in `AddHonuaAI` when registered Honua DI clients share a single `BaseAddress`).
- SSRF and origin guards block private, loopback, metadata, RFC 6890 reserved IPv4/IPv6 ranges, embedded credentials, and cleartext HTTP by default, with an optional `HostAddressResolver` hook for DNS-resolved IP verification.
- Manual `HttpClient` instances used with agent tools should use `HonuaAgentSafetyPolicy.CreateNoRedirectHttpHandler()` (`AllowAutoRedirect = false`) to prevent cross-origin redirect credential leaks or SSRF pivots.
- Recursive JSON and error sanitization strips sensitive keys and scrubs embedded credentials (`?token=`, `Bearer`, `Basic`, `scheme://user:pass@host`) from string values.
- Structured `HonuaToolResult` envelopes serialize `HonuaFailureReceipt` fields and never leak raw stack traces or credentials.
