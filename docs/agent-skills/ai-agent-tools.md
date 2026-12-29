---
type: guide
title: "Skill draft: AI agent tools and safety policy"
description: "Expose AOT-safe HonuaAgentToolkit tools with HonuaAgentSafetyPolicy, export MCP/OpenAI/Anthropic schemas, and confirm mutating geoprocessing calls."
tags: [agent-skills, ai, safety, mcp]
---
# AI Agent Tools and Safety Policy

Status: **draft** (compiled with `TreatWarningsAsErrors`/`IsAotCompatible` and
executed against a mock `HttpMessageHandler`). Targets `7.0.0` / `net11.0`.

> **Trunk API note:** `Honua.Sdk.AI` on trunk registers 8 built-in tools:
> `honua_query_features`, `honua_describe_layer`, `honua_list_scenes`,
> `honua_resolve_scene`, `honua_portal_search`, `honua_gp_list_processes`,
> `honua_gp_execute`, and `honua_admin_diagnostics`. Open PR `#986`
> (incorporating `#988`) adds 5 parity tools (`honua_list_services`,
> `honua_list_layers`, `honua_layer_count`, `honua_layer_extent`,
> `honua_layer_statistics`) and typo suggestions once merged to trunk.

## Read-only discovery and schema export

```csharp
using System.Text.Json;
using Honua.Sdk.AI;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.Processes;

var origin = new Uri("https://demo.honua.io");
var fs = new HonuaFeatureServerClient(httpFs);
var processes = new HonuaProcessesClient(httpGp);

var readOnly = new HonuaAgentToolkit(
    new HonuaAgentClients
    {
        TargetOrigin = origin,
        FeatureServerClient = fs,
        ProcessesClient = processes,
    },
    new HonuaAgentToolkitOptions
    {
        Policy = new HonuaAgentSafetyPolicy { MaxFeatures = 50 },
    });

var listed = readOnly.ListTools();
Console.WriteLine($"available={listed.Count}, omitted={listed.Omitted.Count}");
Console.WriteLine($"mcp={readOnly.ToMcpTools().Count}, openai={readOnly.ToOpenAiTools().Count}, anthropic={readOnly.ToAnthropicTools().Count}");

var args = new Dictionary<string, JsonElement>
{
    ["service_id"] = JsonElement.Parse("\"maui-parcels\""),
    ["layer_id"] = JsonElement.Parse("1"),
    ["where"] = JsonElement.Parse("\"taxacres > 1\""),
    ["limit"] = JsonElement.Parse("10"),
};
var result = await readOnly.InvokeAsync("honua_query_features", args, ct);
Console.WriteLine($"ok={result.Ok}, bytes={result.Metadata?.ResponseBytes}");
```

## Confirmed geoprocessing execution

`honua_gp_execute` is omitted from `ListTools()` until `AllowMutations = true`.
Always supply `ConfirmationHandler` to approve each call explicitly.

```csharp
using System.Text.Json;
using Honua.Sdk.AI;
using Honua.Sdk.AI.Safety;

var mutating = new HonuaAgentToolkit(
    new HonuaAgentClients { TargetOrigin = origin, ProcessesClient = processes },
    new HonuaAgentToolkitOptions
    {
        Policy = new HonuaAgentSafetyPolicy
        {
            AllowMutations = true,
            ConfirmationHandler = (req, _) =>
                ValueTask.FromResult(req.ToolName == "honua_gp_execute"),
        },
    });

var gpArgs = new Dictionary<string, JsonElement>
{
    ["process_id"] = JsonElement.Parse("\"geometry.buffer\""),
    ["inputs"] = JsonElement.Parse("""{"distance":100}"""),
    ["timeout_seconds"] = JsonElement.Parse("5"),
};
var gpResult = await mutating.InvokeAsync("honua_gp_execute", gpArgs, ct);
Console.WriteLine($"gpOk={gpResult.Ok}");
```

## Common traps

- **Set `TargetOrigin` on hand-built clients** (DI-registered clients carry
  their own origin automatically).
- **Private/loopback origins are omitted and rejected** unless
  `AllowPrivateNetworks = true` is set for local development.
- **Invalid arguments return `Ok == false`**, never throw raw stack traces.
