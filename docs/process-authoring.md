---
type: guide
title: "Author a geoprocessing process"
description: "Writing Honua GP processes against the SDK: the contract a process implements, how parameters are declared, and how results are returned."
resource: "honua://capability/process.ogc-api-processes"
tags: [geoprocessing, authoring]
---
# Process authoring and compiled GP tool migration

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST examples below are compatibility workflows.

This guide covers authoring Honua geoprocessing (GP) processes in C# with the
`Honua.Sdk.Processes` authoring API, testing them locally with the in-process
harness, mapping common compiled GP tool idioms onto Honua processes, and
federating an existing compiled .NET GP service during a phased migration.

Honua runs geoprocessing as [OGC API Processes](https://ogcapi.ogc.org/processes/).
A process declares typed inputs and outputs and is executed as an asynchronous
job. Honua GP executors are themselves C#, so for .NET shops the migration path
is **reimplement-as-Honua-process**: compiled GP assemblies cannot be
source-translated, so the logic is re-expressed against the Honua process model.
Federation bridges the gap while that port is in progress.

## When to use what

| Goal | Use |
|---|---|
| Describe a process (id, inputs, outputs) for the catalog | `HonuaProcessAuthoring.DefineProcess(...)` -> `HonuaProcessDefinition` |
| Build a multi-step analysis plan to submit | `HonuaProcessAuthoring.DefinePlan(...)` -> `HonuaProcessExecuteRequest` |
| Write and unit-test executor logic locally | `IHonuaProcessExecutor` + `HonuaProcessTestHarness` |
| Submit a job to a running server | `IHonuaProcessesClient` (see [README](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/src/Honua.Sdk.Processes/README.md)) |

## Authoring a process definition

`HonuaProcessBuilder` produces a `HonuaProcessDefinition` and projects it to the
server's OGC API Processes description shape (the body served at
`GET /ogc/processes/processes/{id}`) via `ToOgcDescription()`.

```csharp
using Honua.Sdk.Processes.Authoring;

var definition = HonuaProcessAuthoring.DefineProcess("geometry.buffer")
    .WithTitle("Buffer")
    .WithDescription("Creates a polygon at a specified distance around each input geometry.")
    .WithCategory("geometry")
    .AddInput("wkb", HonuaProcessParameterValueType.Wkb, p => p
        .WithDisplayName("Input Geometry").Required())
    .AddInput("srid", HonuaProcessParameterValueType.Srid, p => p
        .WithDisplayName("Spatial Reference").Required())
    .AddInput("distance", HonuaProcessParameterValueType.FloatingPoint, p => p
        .WithDisplayName("Buffer Distance").Required())
    .AddInput("geodesic", HonuaProcessParameterValueType.Flag, p => p
        .WithDisplayName("Geodesic").WithDefault("false"))
    .AddOutput("outputFeatureLayer", HonuaProcessArtifactKind.FeatureLayer)
    .Build();

// Serialize to the server's OGC process-description format.
var ogc = definition.ToOgcDescription();
```

### Parameter value types

Each `HonuaProcessParameterValueType` projects to a JSON Schema fragment that
matches what Honua Server emits:

| Value type | Schema `type` | `contentMediaType` |
|---|---|---|
| `Text` | `string` | — |
| `WholeNumber` | `integer` | — |
| `FloatingPoint` | `number` | — |
| `Flag` | `boolean` | — |
| `Wkb` | `string` | `application/wkb` |
| `WkbArray` | `array` | `application/wkb` |
| `Srid` | `integer` | — |
| `LayerId` | `string` | — |

## Authoring an analysis plan

The canonical `honua-geoprocessing` process executes a multi-step plan (a DAG).
`HonuaAnalysisPlanBuilder` authors that plan and wraps it in an execute request.
It validates that every `dependsOn` references a declared step and rejects
duplicate or self-referential steps.

```csharp
var request = HonuaProcessAuthoring.DefinePlan("parcels-near-roads")
    .WithWorkflowFamily("analyze")
    .WithOutputs("featureLayer")
    .AddStep("query", "queryFeatures", s => s.WithInput("layerId", "parcels"))
    .AddGeoprocessStep("buffer", "geometry.buffer", s => s
        .WithInput("distance", 100)     // IFormattable overload -> invariant culture
        .DependsOn("query"))
    .BuildExecuteRequest();

// Submit through the REST client against the canonical process.
var job = await processes.SubmitJobAsync("honua-geoprocessing", request, ct);
```

## Testing an executor locally

Implement `IHonuaProcessExecutor` — the authoring-side mirror of the server's
`IJobExecutor` — so logic written against this SDK ports directly into a
server-hosted executor. Inputs arrive as a flattened `string` dictionary
(matching the server's job parameter contract); progress, logs, and artifacts
flow through `IHonuaProcessExecutionContext`.

```csharp
using System.Globalization;
using Honua.Sdk.Processes.Authoring;

public sealed class BufferExecutor : IHonuaProcessExecutor
{
    public string ProcessId => "geometry.buffer";

    public async Task<HonuaProcessJobResult> ExecuteAsync(
        HonuaProcessJobInput job,
        IHonuaProcessExecutionContext context,
        CancellationToken cancellationToken)
    {
        await context.ReportProgressAsync(0, "starting", cancellationToken);
        var distance = double.Parse(job.GetRequired("distance"), CultureInfo.InvariantCulture);
        // ... run buffer, publish artifact ...
        await context.PublishArtifactAsync("layer://buffered", cancellationToken);
        return HonuaProcessJobResult.Success();
    }
}
```

`HonuaProcessTestHarness` runs the executor in-process. When a
`HonuaProcessDefinition` is supplied, it validates required inputs before
execution and captures everything the executor reported:

```csharp
var harness = new HonuaProcessTestHarness(new BufferExecutor(), definition);

var run = await harness.RunAsync(new Dictionary<string, string>
{
    ["wkb"] = "AAAA",
    ["srid"] = "4326",
    ["distance"] = "100",
});

Assert.True(run.Succeeded);
Assert.Single(run.Artifacts);
Assert.Equal(100, run.Progress[^1].PercentComplete);
```

You can also drive the harness directly from an authored plan step:

```csharp
var plan = HonuaProcessAuthoring.DefinePlan("p")
    .AddGeoprocessStep("buffer", "geometry.buffer", s => s.WithInput("distance", 100))
    .Build();

var run = await harness.RunAsync(plan.Steps[0]);
```

## Compiled GP tool idiom → Honua process mapping

Compiled GP tools cannot be source-translated; the migration is a
reimplementation against the Honua process model. The table maps the idioms a
.NET GP author reaches for onto their Honua equivalents.

| Compiled GP tool idiom | Honua process equivalent |
|---|---|
| `IGPFunction` / `IGPFunction2` tool class | `IHonuaProcessExecutor` (server-side: `IJobExecutor`) |
| `Execute(IArray parameters, ITrackCancel, IGPEnvironmentManager, IGPMessages)` | `ExecuteAsync(HonuaProcessJobInput, IHonuaProcessExecutionContext, CancellationToken)` |
| `ParameterInfo` / `IGPParameter` collection | `HonuaProcessBuilder.AddInput(...)` declarations |
| `IGPParameter.DataType` (`GPFeatureLayer`, `GPLong`, `GPDouble`, `GPBoolean`, `GPSpatialReference`) | `HonuaProcessParameterValueType` (`LayerId`, `WholeNumber`, `FloatingPoint`, `Flag`, `Srid`) |
| Output parameter (output direction) | `HonuaProcessBuilder.AddOutput(...)` + `HonuaProcessJobResult.Outputs` |
| `IGPMessages.AddMessage(...)` | `IHonuaProcessExecutionContext.AppendLogAsync(...)` |
| `IStepProgressor` / `IGPMessages` percent updates | `IHonuaProcessExecutionContext.ReportProgressAsync(percent, phase)` |
| `ITrackCancel.Continue()` polling | `CancellationToken` / `ThrowIfCancellationRequested()` |
| Chained-tool model | `HonuaAnalysisPlanBuilder` plan with `dependsOn` steps |
| One-shot buffer tool call | one `AddGeoprocessStep("buffer", "geometry.buffer", ...)` in a plan |
| Tool returns derived feature class | output artifact of kind `FeatureLayer` |
| Output coordinate system environment setting | step inputs (`srid`) / `HonuaProcessExecutionContext` metadata |
| `GPToolbox` (.tbx) grouping of tools | the process catalog at `/ogc/processes/processes` |
| Synchronous in-process tool execution | asynchronous OGC job (`jobControlOptions: ["async-execute"]`) |

### Worked example

A one-shot buffer of a `parcels` layer by 100 meters becomes an authored plan:

```csharp
var plan = HonuaProcessAuthoring.DefinePlan("buffer-parcels")
    .AddStep("query", "queryFeatures", s => s.WithInput("layerId", "parcels"))
    .AddGeoprocessStep("buffer", "geometry.buffer", s => s
        .WithInput("distance", 100)
        .DependsOn("query"))
    .Build();
```

The buffer logic itself lives in a `geometry.buffer` `IHonuaProcessExecutor`,
unit-tested with `HonuaProcessTestHarness` and then registered with the server's
geoprocessing runtime as an `IJobExecutor`.

## Federating an existing compiled .NET GP service

While compiled GP tools are being reimplemented, the existing compiled .NET GP
service keeps running and is **federated** behind Honua so callers see one
process catalog. The bridge is operational, not a code change in this SDK:

1. **Wrap the legacy service in OGC API Processes.** Expose the legacy GP
   service's tools through an OGC API Processes facade (each legacy tool becomes
   a process with the same input/output contract you would declare with
   `HonuaProcessBuilder`). Author the *descriptions* with this SDK so the
   federated processes advertise the same schema shape as native ones.
2. **Register the facade as a federated process source** in Honua Server so its
   processes appear alongside native ones in `/ogc/processes/processes`. Honua
   routes execution for those ids to the legacy facade.
3. **Migrate tool-by-tool.** As each compiled GP tool is reimplemented as a
   native `IJobExecutor`, flip its process id from the federated facade to the
   native executor. The process id and I/O contract are unchanged, so callers
   and authored plans are unaffected.
4. **Decommission the facade** once every tool has a native executor.

Authoring descriptions for both the federated and native versions with the same
`HonuaProcessBuilder` code keeps the contract identical across the cutover, which
is what makes the tool-by-tool swap transparent to clients.

> Scope note: a codemod that automatically translates compiled .NET
> tools is **not** feasible and is out of scope. Federation plus manual
> reimplementation is the supported path.

## Bounded REST execution

The shipped `HonuaProcessesClient` implements these convenience methods. Their
default `IHonuaProcessesClient` implementations throw `NotSupportedException`,
allowing existing custom clients to keep implementing the lifecycle methods
without adopting the optional helpers. Custom implementations can opt in by
implementing the new methods.

The REST helper submits once, omits `Prefer` when the process advertises
`sync-execute`, and otherwise sends `Prefer: respond-async`. One elapsed timeout
covers discovery, submission, polling delays, and result retrieval. Asynchronous
fallback requires advertised `async-execute`; missing or unsupported execution
modes fail before submission. This snippet
uses the server's actual `wkb` input name with a GeoJSON value:

```csharp
using System.Text.Json;

using var point = JsonDocument.Parse("""
    {"type":"Point","coordinates":[-157.86,21.31]}
    """);
var completed = await processes.ExecuteSyncAsync(
    "geometry.buffer",
    new Dictionary<string, JsonElement>
    {
        ["wkb"] = point.RootElement,
        ["srid"] = JsonSerializer.SerializeToElement(4326),
        ["distance"] = JsonSerializer.SerializeToElement(0.01) // degrees in EPSG:4326
    },
    timeout: TimeSpan.FromMinutes(2),
    cancellationToken: cancellationToken);
foreach (var output in completed.Document!.Outputs)
    Console.WriteLine($"{output.Key}: {output.Value}");
```

Document outputs retain the server's qualified inline `value`/`mediaType`
objects. For raw output, pass `HonuaProcessExecuteRequest` with `Response = "raw"`;
the result exposes original `RawContent` bytes and the full `MediaType`, including
multipart parameters. `Job` identifies an asynchronous execution when observed.

For a previously submitted job, call
`WaitForTerminalAsync(jobId, timeout, cancellationToken: cancellationToken)`.
Only `successful` returns normally; `failed` and `dismissed` throw
`HonuaProcessesException`. A local timeout also throws that exception with
`FailureKind == HonuaFailureKind.Timeout` and the observed `JobId`, while caller cancellation
remains `OperationCanceledException`. Neither operation dismisses the remote job
on a local timeout or cancellation. Sync HTTP errors preserve server problem details;
a synchronous response may not expose a job ID.
Configured request and response-body timeouts, including the registered resilience
pipeline's timeouts, also preserve the observed job ID in `HonuaProcessesException`.
The original transport exception remains available as the inner exception.

## See also

- [Buffer → clip console example](https://github.com/honua-io/honua-sdk-dotnet/tree/trunk/examples/GeoprocessingBufferClipConsole) —
  execute a real GeoJSON buffer, then clip an inline feature layer using the
  returned polygon with `ExecuteSyncAsync` and one bounded wait per stage.

- [`Honua.Sdk.Processes` README](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/src/Honua.Sdk.Processes/README.md) — REST
  client surface for submitting and polling jobs.
- [Geometry analysis](geometry-analysis.md) — client-side geometry helpers.
