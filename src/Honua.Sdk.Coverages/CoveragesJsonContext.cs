// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;
using Honua.Sdk.Coverages.Models;

namespace Honua.Sdk.Coverages;

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(OgcCoveragesLandingPage))]
[JsonSerializable(typeof(OgcCoveragesConformance))]
[JsonSerializable(typeof(OgcCoverageCollectionsResponse))]
[JsonSerializable(typeof(OgcCoverageCollection))]
[JsonSerializable(typeof(OgcCoverageSchema))]
[JsonSerializable(typeof(JsonElement))]
internal sealed partial class CoveragesJsonContext : JsonSerializerContext;
