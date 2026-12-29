---
name: ogc-wfs-and-edr
description: Query and transact OGC WFS 2.0 feature types and retrieve OGC API Environmental Data Retrieval (EDR) position and cube coverages using Honua.Sdk.OgcFeatures.
---

# OGC WFS 2.0 and OGC API EDR

Target: `Honua.Sdk.OgcFeatures` (`7.0.0`, `net11.0`). Enable `o.UseWfs = true` in `AddHonua(...)` (or call `AddHonuaWfs(...)`) and register EDR via `services.AddHonuaEdr(...)`.

## 1. Discover WFS feature types and stream bounded pages

Inspect `GetCapabilitiesAsync` and `DescribeFeatureTypeAsync` before querying. Use `GetFeaturePagesAsync` when setting `MaxPages` (passing `MaxPages` to `GetFeaturesAsyncEnumerable` throws `ArgumentException` because a flat stream cannot signal early truncation).

```csharp
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Models;

public static class WfsQueryWorkflow
{
    public static async Task<(long? Total, List<WfsFeature> Sample)> QueryInBboxAsync(
        IHonuaWfsClient wfs, string typeName, WfsBoundingBox bbox, CancellationToken ct)
    {
        var caps = await wfs.GetCapabilitiesAsync(ct);
        if (!caps.FeatureTypes.Any(ft => string.Equals(ft.Name, typeName, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"WFS feature type '{typeName}' is not advertised.");
        }

        _ = await wfs.DescribeFeatureTypeAsync(typeName, ct);
        var total = await wfs.GetFeatureCountAsync(typeName, cancellationToken: ct);
        var features = new List<WfsFeature>();
        var request = new GetFeaturesRequest { TypeNames = typeName, Count = 100, MaxPages = 10, Bbox = bbox };
        await foreach (var page in wfs.GetFeaturePagesAsync(request, ct))
        {
            features.AddRange(page.Features);
        }
        return (total, features);
    }
}
```

## 2. Submit WFS-T transactions and verify operation receipts

Use `IHonuaWfsTransactionClient.TransactionAsync` with `RollbackOnFailure = true` and inspect `OperationResults` alongside summary counts.

```csharp
using System.Text.Json;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wfs.Models;

public static class WfsTransactionWorkflow
{
    public static async Task<WfsTransactionResponse> InsertPointAsync(
        IHonuaWfsTransactionClient wfs, string typeName, JsonElement nameValue, double lon, double lat, CancellationToken ct)
    {
        var coords = $"[{lon.ToString(System.Globalization.CultureInfo.InvariantCulture)},{lat.ToString(System.Globalization.CultureInfo.InvariantCulture)}]";
        var response = await wfs.TransactionAsync(new WfsTransactionRequest
        {
            RollbackOnFailure = true,
            Operations =
            [
                new WfsInsertOperation
                {
                    TypeName = typeName,
                    Handle = "insert-site-1",
                    Properties = new Dictionary<string, JsonElement> { ["name"] = nameValue },
                    Geometry = new GeoJsonGeometry { Type = "Point", Coordinates = JsonElement.Parse(coords) },
                },
            ],
        }, ct);

        return response;
    }
}
```

## 3. Query OGC API EDR position and cube coverages

```csharp
using Honua.Sdk.OgcFeatures.Edr;
using Honua.Sdk.OgcFeatures.Edr.Models;

public static class EdrQueryWorkflow
{
    public static async Task<(EdrCoverageResponse? Point, EdrCoverageResponse? Cube)> QueryWeatherAsync(
        IHonuaEdrClient edr, string collectionId, CancellationToken ct)
    {
        _ = await edr.GetCollectionsAsync(ct);
        var point = await edr.QueryPositionAsync(collectionId, new EdrPositionRequest
        {
            Coords = "POINT(-157.8583 21.3069)",
            ParameterNames = ["temperature"],
            DateTime = "2026-06-01T00:00:00Z/2026-06-02T00:00:00Z",
        }, ct);
        var cube = await edr.QueryCubeAsync(collectionId, new EdrCubeRequest
        {
            Bbox = "-158.1,21.2,-157.7,21.5",
            ParameterNames = ["temperature"],
            ResolutionX = 10,
        }, ct);
        return (point, cube);
    }
}
```

## Common traps

- **`UseWfs` defaults to `false`**: enable `o.UseWfs = true` in `AddHonua(...)` or call `services.AddHonuaWfs(...)`; register EDR with `services.AddHonuaEdr(...)`.
- **Use `GetFeaturePagesAsync` with `MaxPages`**: passing `MaxPages` to `GetFeaturesAsyncEnumerable` throws `ArgumentException` so truncation is never silent.
- **Avoid reflection in Native AOT**: build `JsonElement` values with `JsonElement.Parse(...)` or a source-generated `JsonSerializerContext` rather than `JsonSerializer.Serialize(string)`.
- **EDR queries can return `null`**: `QueryPositionAsync` and `QueryCubeAsync` return `null` on empty / HTTP 204 responses.
