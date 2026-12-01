// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;
using Honua.Sdk.OgcFeatures.Temporal.Models;

namespace Honua.Sdk.OgcFeatures.Temporal;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(TemporalCapabilities))]
[JsonSerializable(typeof(TemporalDeferredCapabilities))]
[JsonSerializable(typeof(TemporalAsOfResult))]
[JsonSerializable(typeof(TemporalFeatureState))]
[JsonSerializable(typeof(TemporalDiffResult))]
[JsonSerializable(typeof(TemporalDiffSummary))]
[JsonSerializable(typeof(TemporalFeatureDiff))]
[JsonSerializable(typeof(TemporalFieldChange))]
[JsonSerializable(typeof(TemporalTimelineResult))]
[JsonSerializable(typeof(TemporalRevision))]
[JsonSerializable(typeof(TemporalRollbackPlan))]
[JsonSerializable(typeof(TemporalRollbackFinding))]
[JsonSerializable(typeof(TemporalRollbackJob))]
[JsonSerializable(typeof(TemporalResolvedCheckpoint))]
[JsonSerializable(typeof(TemporalAttribution))]
[JsonSerializable(typeof(TemporalRollbackPlanRequestBody))]
[JsonSerializable(typeof(TemporalRollbackExecuteRequestBody))]
[JsonSerializable(typeof(TemporalCheckpointRequestBody))]
[JsonSerializable(typeof(IReadOnlyDictionary<string, JsonElement>))]
[JsonSerializable(typeof(Dictionary<string, JsonElement>))]
internal sealed partial class TemporalJsonContext : JsonSerializerContext
{
}
