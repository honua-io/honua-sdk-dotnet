# Honua.Sdk.Arrow

Opt-in Apache Arrow columnar streaming extensions for `Honua.Sdk.OgcFeatures` and `Honua.Sdk.GeoServices`.

## Install

```bash
dotnet add package Honua.Sdk.Arrow
```

## Usage

Stream `Apache.Arrow.RecordBatch` values directly from OGC API Features (`f=arrow`) or GeoServices FeatureServer (`f=arrow`) without buffering JSON:

```csharp
using Honua.Sdk.Arrow;

await foreach (var batch in ogcClient.GetItemsArrowBatchesAsync("parcels", cancellationToken))
{
    using (batch)
    {
        Console.WriteLine($"Rows: {batch.Length}, Columns: {batch.ColumnCount}");
    }
}

await foreach (var batch in featureServerClient.QueryArrowBatchesAsync("parcels", layerId: 0, cancellationToken))
{
    using (batch)
    {
        Console.WriteLine($"Rows: {batch.Length}");
    }
}
```
