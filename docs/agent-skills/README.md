---
type: index
title: "Starter agent skills (drafts)"
description: "Unadmitted starter agent skill drafts for Honua.Sdk 7.0.0 (net11.0), verified by an in-tree xUnit compile and mock-handler execution test."
tags: [agent-skills, drafts, dotnet]
---
# Starter Agent Skills (Drafts)

These guides are **unadmitted starter drafts** for coding agents using the
`Honua.Sdk` `7.0.0` (`net11.0`) packages. They live under `docs/agent-skills/`
so no unverified or fabricated certification records exist under `certification/`.

## Draft skills

- [Connect and query FeatureServer and OGC Features](connect-and-query.md) — `HonuaFeatureServerClient` metadata, counts, bounded queries, statistics, paging, and `HonuaOgcFeaturesClient` collection reads.
- [Offline sync and safe feature edits](offline-sync-and-edits.md) — `ApplyEditsAsync` partial-failure inspection (HTTP 200 trap), `JsonFileOfflineSyncStore`, and `OfflineSyncEngine`.
- [AI agent tools and safety policy](ai-agent-tools.md) — `HonuaAgentToolkit`, `HonuaAgentSafetyPolicy`, schema exports, `InvokeAsync`, and confirmed `honua_gp_execute` against trunk's 8 built-in tools (noting open PR `#986` / merged `#988` adds 5 parity tools once merged to trunk).

## Local verification

Every snippet pattern is compiled with `TreatWarningsAsErrors=true` and
`IsAotCompatible=true` and executed against a mock `HttpMessageHandler` in
`tests/Honua.Sdk.MetaSmoke.Tests/AgentSkillsSnippetTests.cs`. No live
`certification/skill-evals/*.json` record is claimed here.
