# Honua .NET SDK Agent Skills

Agent skills in this directory give coding agents concise, AOT-safe procedures
for advanced `Honua.Sdk.*` (`7.0.0`, `net11.0`) workflows. Each skill covers
one focused area with verified public API signatures from `src/`.

## Available skills

| Skill | Focus |
| --- | --- |
| [grpc-streaming-and-aot](grpc-streaming-and-aot/SKILL.md) | Native AOT-safe `AddHonua` / `HonuaClient` DI setup, gRPC unary/streaming feature queries, and idempotent keyed edits |
| [cloud-native-cog-zarr-pmtiles](cloud-native-cog-zarr-pmtiles/SKILL.md) | HTTP byte-range reads and transfer budgets for Cloud-Optimized GeoTIFFs (COG), Zarr arrays, and PMTiles archives |
| [geoprocessing-workflows](geoprocessing-workflows/SKILL.md) | OGC API Processes discovery, bounded sync/async job execution with idempotency keys, and fluent spatial analysis chains |
| [ogc-wfs-and-edr](ogc-wfs-and-edr/SKILL.md) | OGC WFS 2.0 paged queries and WFS-T transactions, plus OGC API EDR position and cube coverage retrieval |

## Automated verification

Every skill in this directory is validated by two automated gates:

1. **Skill lint + AOT snippet compiler (`scripts/verify_skills.py`)** — checks
   YAML frontmatter (`name` matches directory, non-empty `description`), enforces
   the `<= 120`-line budget and retired-vocabulary rules, and compiles every
   fenced `csharp` block against `src/Honua.Sdk/Honua.Sdk.csproj` with
   `TreatWarningsAsErrors=true` and `IsAotCompatible=true` (0 `IL*` warnings).
2. **Mock-handler execution tests (`tests/Honua.Sdk.MetaSmoke.Tests/ComplementarySkillsExecutionTests.cs`)**
   — executes each skill's DI registration and client request/response flows
   end-to-end against deterministic mock handlers.
