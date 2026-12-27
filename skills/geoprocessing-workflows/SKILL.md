---
name: geoprocessing-workflows
description: Discover OGC API Processes, execute bounded sync or polled async jobs with idempotency keys, and compose fluent spatial analysis chains using Honua.Sdk.Processes.
---

# OGC API Processes and Geoprocessing Workflows

Target: `Honua.Sdk.Processes` (`7.0.0`, `net11.0`). Registered by default via `AddHonua(...)` (`UseProcesses = true`) or standalone via `AddHonuaProcesses(...)`.

## 1. Discover processes and run bounded async jobs

Inspect process inputs via `GetProcessAsync` before submitting. Always pass a finite `timeout` and a caller-generated `IdempotencyKey` so retries never spawn duplicate server jobs.

```csharp
using System.Text.Json;
using Honua.Sdk.Processes;
using Honua.Sdk.Processes.Models;

public static class ProcessJobWorkflow
{
    public static async Task<HonuaProcessResults> RunAsyncJobAsync(
        IHonuaProcessesClient processes,
        string processId,
        IReadOnlyDictionary<string, JsonElement> inputs,
        string idempotencyKey,
        CancellationToken ct)
    {
        var catalog = await processes.ListProcessesAsync(ct);
        if (!catalog.Processes.Any(p => string.Equals(p.Id, processId, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"Process '{processId}' is not advertised by this server.");
        }

        _ = await processes.GetProcessAsync(processId, ct);
        var request = new HonuaProcessExecuteRequest
        {
            Inputs = HonuaProcessExecuteInputs.FromDirectInputs(inputs),
            IdempotencyKey = idempotencyKey,
        };

        var job = await processes.SubmitJobAsync(processId, request, ct);
        var finalStatus = await processes.WaitForTerminalAsync(
            job.JobId, timeout: TimeSpan.FromMinutes(2), pollingInterval: TimeSpan.FromSeconds(2), ct);
        if (!string.Equals(finalStatus.Status, "successful", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Job '{finalStatus.JobId}' ended with '{finalStatus.Status}': {finalStatus.Message}");
        }

        return await processes.GetJobResultsAsync(finalStatus.JobId, ct);
    }

    public static Task<HonuaProcessExecutionResponse> RunBoundedSyncAsync(
        IHonuaProcessesClient processes, string processId, IReadOnlyDictionary<string, JsonElement> inputs, CancellationToken ct) =>
        processes.ExecuteSyncAsync(
            processId,
            new HonuaProcessExecuteRequest { Inputs = HonuaProcessExecuteInputs.FromDirectInputs(inputs) },
            timeout: TimeSpan.FromSeconds(30),
            cancellationToken: ct);
}
```

## 2. Compose multi-step fluent spatial analysis chains

Use `HonuaLayerReference.FromCatalogLayer` (or `FromGeoJson`) with `processes.Chain(...)` to wire intermediate job outputs automatically and derive deterministic per-step idempotency keys from `IdempotencyPrefix`.

```csharp
using Honua.Sdk.Processes;

public static class FluentGeoprocessingWorkflow
{
    public static Task<HonuaGeoprocessingChainResult> BufferAndClipAsync(
        IHonuaProcessesClient processes, int parcelsLayerId, string clipBoundaryGeoJson, string idempotencyPrefix, CancellationToken ct)
    {
        var parcels = HonuaLayerReference.FromCatalogLayer(
            parcelsLayerId,
            new HonuaLayerSelection { Where = "taxacres > 1", OutFields = ["objectid", "tmk_txt"] });
        var clipBoundary = HonuaLayerReference.FromGeoJson(clipBoundaryGeoJson);

        var options = new HonuaGeoprocessingChainOptions
        {
            IdempotencyPrefix = idempotencyPrefix,
            Execution = new HonuaGeoprocessingExecutionOptions
            {
                Timeout = TimeSpan.FromMinutes(2),
                PollingInterval = TimeSpan.FromSeconds(2),
            },
        };

        return processes
            .Chain(parcels, options)
            .Buffer(250, new HonuaBufferOptions { Unit = "meters", Dissolve = true })
            .Clip(clipBoundary)
            .RunAsync(ct);
    }
}
```

## Common traps

- **Overlay inputs (`Clip`, `Intersect`, `Union`, `Erase`)** require `FromGeoJson(...)` or `FromArtifact(...)` (not `FromCatalogLayer(...)`, which throws `ArgumentException`).
- **Always set `IdempotencyKey` / `IdempotencyPrefix`**: transient HTTP retries without a key can submit duplicate expensive jobs.
- **Check `finalStatus.Status` before `GetJobResultsAsync`**: failed or dismissed jobs do not produce successful result documents; call `DismissJobAsync(jobId)` when cancelling.
- **Stay AOT-safe on inputs**: construct `JsonElement` values with `JsonElement.Parse(...)` and pass them via `HonuaProcessExecuteInputs.FromDirectInputs(...)` instead of reflection serialization.
