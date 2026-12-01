# Buffer and clip with OGC API Processes

> **Native application path:** [gRPC for live data and edits; PMTiles, GeoParquet and COG through the CDN](../../docs/native-data-paths.md). Start there for native .NET gRPC setup, signed private URLs and regeneration after changes. OGC API and GeoServices REST examples below are compatibility workflows.

This sample runs the fluent geoprocessing chain
`processes.Chain(seedPoints, chainOptions).Buffer(1000, new HonuaBufferOptions { Unit = "meters" }).Clip(clipBoundary).RunAsync(...)`
against a live Honua Server. It buffers an inline GeoJSON point near Honolulu by 1,000 meters
via `analytics.buffer-aggregate-managed` (dispatched automatically for inline GeoJSON inputs),
then threads the upstream result into `overlay.clip` to clip the buffered polygon against an
inline study-area polygon.

```bash
export HONUA_BASE_URL=https://your-honua-server
export HONUA_API_KEY=your-api-key           # if required by your deployment
# export HONUA_BEARER_TOKEN=your-token      # alternative authentication
dotnet run --project examples/GeoprocessingBufferClipConsole
```

The target server must advertise and execute `analytics.buffer-aggregate-managed` and
`overlay.clip`. Authenticated remote targets require HTTPS; loopback HTTP supports local
development.

Both inline GeoJSON inputs declare `EPSG:4326` (`HonuaCrsReference.FromEpsg(4326)`), which the
SDK encodes as `data:application/geo+json;base64,...` `input`/`clip` URIs alongside
`sourceCrs = "EPSG:4326"`. The chain derives deterministic `Idempotency-Key` headers per step
from `IdempotencyPrefix` (`<prefix>-1-buffer`, `<prefix>-2-clip`).

Each step uses document-mode execution with a two-minute wait timeout. Ctrl+C cancels local
waiting while leaving any admitted server job available for inspection; failures print the HTTP
status code and observed job ID when available.

After both steps succeed, the sample writes the serialized `HonuaProcessResults` documents to
`buffer.json` and `clip.json` in a unique `buffer-clip-*` directory and prints each step's
resolved process ID, local `file:` URI, server job ID, and derived idempotency key.

CI compiles this sample with warnings as errors. Unit tests verify SDK wire behavior against
fixtures; a live server run and published-package receipt remain separate evidence.
