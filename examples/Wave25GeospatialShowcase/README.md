# Wave25GeospatialShowcase

Self-contained, zero-external-server console sample demonstrating Honua .NET SDK geospatial
capabilities with deterministic in-process HTTP handlers and embedded binary fixtures:

- **Branch Versioning** (`IHonuaVersionManagementClient`): create version, `BeginReadSessionAsync`,
  `BeginEditSessionAsync`, `ReconcileAsync`, `InspectConflictsAsync`, `ResolveConflictsAsync`, and
  `PostAsync`.
- **Cloud-Native Formats** (`HonuaPmTilesClient`, `HonuaZarrClient`,
  `FlatGeobufVectorPayloadReader`, `GeoParquetVectorPayloadReader`).
- **Terrain and VectorTileServer** (`IHonuaTerrainClient` for Terrain-RGB + Quantized-Mesh,
  `TerrainElevationDecoder`, and `IHonuaVectorTileServerClient`).
- **MapServer, WMS, and WMTS** (`IHonuaMapServerClient`, `IHonuaWmsClient`, `IHonuaWmtsClient`).
- **Printing, StaticMap, Temporal, H3, and WebSocket Streams** (`IHonuaPrintingClient`,
  `IHonuaStaticMapClient`, `IHonuaTemporalClient`, `QueryH3Async`, and
  `HonuaFeatureStreamClient` + `FeatureStreamEventBuffer`).

## Run

No live Honua Server or environment variables are required:

```bash
dotnet run --project examples/Wave25GeospatialShowcase/Wave25GeospatialShowcase.csproj
```

## Related Guides

- [Branch versioning](../../docs/branch-versioning.md)
- [Cloud-native formats](../../docs/cloud-native-formats.md)
- [Terrain and VectorTileServer](../../docs/terrain-and-vector-tiles.md)
- [MapServer, WMS, and WMTS](../../docs/map-wms-wmts.md)
- [Printing, StaticMap, temporal history, H3, and WebSocket streams](../../docs/printing-static-temporal-h3-streaming.md)
