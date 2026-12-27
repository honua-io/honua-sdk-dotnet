---
name: grpc-streaming-and-aot
description: Register Native AOT-safe Honua .NET SDK clients with AddHonua, stream features over gRPC with QueryFeaturesStreamAsync, and submit idempotent keyed edits via HonuaGrpcClient.
---

# gRPC Feature Streaming and Native AOT Setup

Target: `Honua.Sdk`, `Honua.Sdk.Grpc`, `Honua.Sdk.Abstractions` (`7.0.0`, `net11.0`).

## 1. Register AOT-safe clients with `AddHonua`

`HonuaSdkOptions.BaseAddress` is required (no localhost default). `UseGrpc`, `UseProcesses`, `UseCog`, `UseOgcFeatures`, and `UseAdmin` default to `true`; opt in explicitly to `UseWfs`, `UseZarr`, `UsePmTiles`, or `UseGeoServices`.

```csharp
using Honua.Sdk;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Grpc;
using Microsoft.Extensions.DependencyInjection;

public static class GrpcAotSetup
{
    public static IServiceCollection RegisterHonua(
        IServiceCollection services, Uri baseAddress, Uri? grpcAddress, IHonuaAccessTokenProvider tokenProvider) =>
        services.AddHonua(o =>
        {
            o.BaseAddress = baseAddress;
            o.GrpcBaseAddress = grpcAddress;
            o.GrpcTransport = HonuaGrpcTransport.Automatic;
            o.AccessTokenProvider = tokenProvider;
            o.UseGrpc = true;
            o.UseCog = true;
            o.UseProcesses = true;
            o.UseWfs = true;
        });

    public static HonuaClient CreateStandalone(Uri baseAddress, string apiKey) =>
        HonuaClient.Create(baseAddress, o => { o.ApiKey = apiKey; o.UseGrpc = true; });
}
```

## 2. Run unary and server-streaming gRPC feature queries

Use `QueryFeaturesStreamAsync` with `UsePositionalAttributes` and `UsePackedCoordinates` for large layers so pages stream without buffering the full result set.

```csharp
using Honua.Sdk.Grpc;
using Honua.Sdk.Grpc.Models;

public static class GrpcFeatureStreaming
{
    public static Task<QueryFeaturesResponse> QueryPageAsync(
        IHonuaGrpcClient grpc, string serviceId, int layerId, CancellationToken ct) =>
        grpc.QueryFeaturesAsync(new QueryFeaturesRequest
        {
            ServiceId = serviceId,
            LayerId = layerId,
            Where = "status = 'open'",
            Fields = ["objectid", "name", "status"],
            IncludeGeometry = false,
            Limit = 100,
        }, ct);

    public static async Task<int> StreamAllCountAsync(
        IHonuaGrpcClient grpc, string serviceId, int layerId, CancellationToken ct)
    {
        var total = 0;
        var request = new QueryFeaturesRequest
        {
            ServiceId = serviceId,
            LayerId = layerId,
            Fields = ["objectid", "name"],
            UsePositionalAttributes = true,
            UsePackedCoordinates = true,
        };
        await foreach (var page in grpc.QueryFeaturesStreamAsync(request, ct))
        {
            total += page.Features.Count;
        }
        return total;
    }
}
```

## 3. Send idempotent keyed edits and inspect partial failures

Always attach `IdempotencyKey` on retries and check both top-level `Error` and per-feature `UpdateResults` / `AddResults` / `DeleteResults`.

```csharp
using Honua.Sdk.Grpc;
using Honua.Sdk.Grpc.Models;

public static class GrpcKeyedEdits
{
    public static async Task<IReadOnlyList<EditResult>> UpdateStatusAsync(
        IHonuaGrpcClient grpc, string serviceId, int layerId, long objectId, string idempotencyKey, CancellationToken ct)
    {
        var response = await grpc.ApplyEditsAsync(new ApplyEditsRequest
        {
            ServiceId = serviceId,
            LayerId = layerId,
            Updates = [new Feature { Id = objectId, Attributes = new Dictionary<string, object?> { ["status"] = "verified" } }],
            RollbackOnFailure = true,
            IdempotencyKey = idempotencyKey,
        }, ct);
        if (response.Error is not null)
        {
            throw new InvalidOperationException($"Edit failed ({response.Error.Code}): {response.Error.Message}");
        }
        return response.UpdateResults.Where(r => !r.Success).ToArray();
    }
}
```

## Common traps

- **`BaseAddress` is mandatory**: leaving it `null` throws during registration validation.
- **`GrpcTransport.Automatic`**: selects gRPC-Web on `https://` endpoints and native h2c gRPC on `http://`; set `GrpcBaseAddress` if gRPC runs on a dedicated port.
- **Native AOT (`PublishAot=true`)**: never pass arbitrary POCOs to reflection-based `JsonSerializer.Serialize`; use `JsonElement` or a source-generated `JsonSerializerContext`.
- **Dispose standalone `HonuaClient`**: wrap `HonuaClient.Create(...)` in `await using` so channels and `HttpClient` pools release cleanly.
