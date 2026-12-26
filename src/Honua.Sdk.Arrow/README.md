# Honua.Sdk.Arrow

> Requires .NET 11 (`net11.0`) — all Honua .NET SDK packages target `net11.0` only to match the pinned toolchain in `global.json`.

Opt-in Apache Arrow columnar streaming extensions for `Honua.Sdk.OgcFeatures` and `Honua.Sdk.GeoServices`.

## Install

```bash
dotnet add package Honua.Sdk.Arrow
```

## Usage

Stream `Apache.Arrow.RecordBatch` values directly from GeoServices FeatureServer or OGC API Features (`f=arrow`) without buffering JSON.
Both methods read page after page until a page is empty. OGC API Features does not define an `offset` parameter: when a server ignores it, the second page equals the first and the read throws. Set `OgcItemsParams.MaxPages` to 1 to read only the first page of such a server, with `Limit` as its size. Honua Server writes Arrow for FeatureServer only, so read OGC API Features this way from servers that offer it:

```csharp
using Honua.Sdk.Arrow;

await foreach (var batch in featureServerClient.QueryArrowBatchesAsync("parcels", layerId: 0, cancellationToken))
{
    using (batch)
    {
        Console.WriteLine($"Rows: {batch.Length}");
    }
}

await foreach (var batch in ogcClient.GetItemsArrowBatchesAsync("parcels", cancellationToken))
{
    using (batch)
    {
        Console.WriteLine($"Rows: {batch.Length}, Columns: {batch.ColumnCount}");
    }
}
```
