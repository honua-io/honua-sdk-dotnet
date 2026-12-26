# Honua.Sdk.Grpc

> Requires .NET 11 (`net11.0`) — all Honua .NET SDK packages target `net11.0` only to match the pinned toolchain in `global.json`.

gRPC client for Honua native services. Provides typed FeatureService queries,
server-side streaming for large result sets, apply-edits with spatial filters,
and ProcessService job lifecycle access for native hosts. HTTPS addresses use
gRPC-Web by default, so the client reaches deployments whose edge carries only
gRPC-Web; set `Transport` to override. Statistics and group-by queries need the
GeoServices FeatureServer client.

Part of the [Honua .NET SDK](https://github.com/honua-io/honua-sdk-dotnet) — see the
repo README for the full package catalog, browser/WASM support, authentication, and
release policy.

## Install

Stable releases are on [nuget.org](https://www.nuget.org/packages/Honua.Sdk.Grpc/) and install anonymously. An unversioned add resolves to the newest stable release (the current SDK version is in the [repo README](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/README.md#status)). Prereleases stay on the authenticated GitHub Packages feed; see [INSTALL.md](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/INSTALL.md).

```bash
dotnet add package Honua.Sdk.Grpc
```

## Quick usage

```csharp
using Honua.Sdk.Grpc;
using Honua.Sdk.Grpc.Extensions;
using Honua.Sdk.Grpc.Models;
using Microsoft.Extensions.DependencyInjection;

var services = new ServiceCollection();
services.AddHonuaGrpc(o => o.BaseAddress = new Uri("https://your-honua-server"));
using var provider = services.BuildServiceProvider();

var client = provider.GetRequiredService<IHonuaGrpcClient>();

var response = await client.QueryFeaturesAsync(
    new QueryFeaturesRequest
    {
        ServiceId = "parcels",
        LayerId = 0,
        Where = "city = 'Boulder'",
        Fields = ["objectid", "parcel_no"],
        Limit = 500,
    },
    cancellationToken);

await foreach (var page in client.QueryFeaturesStreamAsync(
    new QueryFeaturesRequest { ServiceId = "parcels", LayerId = 0 },
    cancellationToken))
{
    Console.WriteLine($"Page with {page.Features.Count} features");
}
```

Native Console and MAUI hosts can also resolve `IHonuaProcessGrpcClient` for
the server-backed ProcessService path: validate plans, run dry runs, submit
jobs, inspect job state, retrieve results, and cancel jobs while reusing the
shared job models from `Honua.Sdk.Processes`.

```csharp
using Honua.Sdk.Processes.Models;

var process = provider.GetRequiredService<IHonuaProcessGrpcClient>();

var plan = new HonuaAnalysisPlan
{
    PlanId = "plan-1",
    WorkflowFamily = "analyze",
    Outputs = ["featureLayer"],
    Steps =
    [
        new HonuaPlanStep
        {
            StepId = "buffer",
            Kind = "geoprocess",
            ProcessId = "geometry.buffer",
            Inputs = new Dictionary<string, string>
            {
                ["wkb"] = "AAAA",
                ["srid"] = "4326",
                ["distance"] = "25"
            }
        }
    ]
};

var validation = await process.ValidatePlanAsync(plan, cancellationToken);
var dryRun = await process.DryRunPlanAsync(plan, cancellationToken);
var job = await process.SubmitJobAsync(plan, cancellationToken: cancellationToken);
var status = await process.GetJobAsync(job.JobId, cancellationToken);

Console.WriteLine($"{validation.Valid}: {dryRun.Valid}: {status.Status}");
```

`HonuaProcessGrpcClient` uses the same `HonuaGrpcClientOptions` auth,
deadline, retry, and `PrimaryHttpMessageHandlerFactory` behavior as the
FeatureService client. Browser hosts should use `Honua.Sdk.Processes` REST
instead of native gRPC.

`HonuaProcessJobStatus.Status`, `HonuaProcessJobProgress.State`, and
`HonuaProcessExecutionResult.Status` are normalized to the OGC API Processes
status values (`accepted`, `running`, `successful`, `failed`, `dismissed`)
across both the REST and gRPC adapters so consumers get one contract
regardless of transport.

`ExecutePlanAsync` and `ExecutePlanStreamAsync` are thin wrappers for the
ProcessService proto methods. Current Honua Server deployments may return
`Unimplemented` for those calls until synchronous execute and execute-stream
support lands; use `SubmitJobAsync`, `GetJobAsync`, `GetJobResultAsync`, and
`CancelJobAsync` for current server contract coverage.

DI-resolved `IHonuaGrpcClient`, `IHonuaProcessGrpcClient`, and
`IHonuaSceneGrpcClient` instances are container-owned. Let the service provider
dispose the underlying channel at shutdown; manually constructed concrete
clients and opened `IHonuaSceneTileGrpcClient` deliveries remain responsible
for their own disposal.

### Canonical 3D Scene discovery and `TileService` delivery

Hosts can resolve `IHonuaSceneGrpcClient` to list, inspect, and resolve 3D
scenes over `geospatial.v1.SceneService` and open a bound
`IHonuaSceneTileGrpcClient` strictly from the server-authored
`HonuaSceneGrpcTileDelivery` returned by `ResolveSceneAsync`:

```csharp
var scenes = provider.GetRequiredService<IHonuaSceneGrpcClient>();
var resolution = await scenes.ResolveSceneAsync("downtown-buildings", cancellationToken);

var tileEndpoint = resolution.SelectGrpcTileEndpoint("3d-tiles");
if (tileEndpoint?.GrpcTile is { } delivery)
{
    await using var tiles = scenes.OpenTileDelivery(delivery);
    var rootTile = await tiles.GetTileAsync("root", cancellationToken);
}
```

The tile client sends the credentials of the scene client, so it only opens a delivery on the origin of `BaseAddress`.
When another host serves the tiles, name its origin:

```csharp
options.AllowedTileOrigins = [new Uri("https://tiles.example.com")];
```

## Documentation

- [Quickstart](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/quickstart.md)
- [Authentication](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/authentication.md)
- [Console client contracts](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/console-client-contracts.md)
- [Troubleshooting](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/troubleshooting.md)
- [Feature edits](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/docs/feature-edits.md)

## License

[Apache 2.0](https://github.com/honua-io/honua-sdk-dotnet/blob/trunk/LICENSE)
