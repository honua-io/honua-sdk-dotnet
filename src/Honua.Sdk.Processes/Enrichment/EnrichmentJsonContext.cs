// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Processes.Enrichment;

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(EnrichmentCatalogResponse))]
[JsonSerializable(typeof(EnrichmentDatasetsResponse))]
[JsonSerializable(typeof(EnrichmentDatasetMetadata))]
[JsonSerializable(typeof(EnrichmentRequest))]
internal sealed partial class EnrichmentJsonContext : JsonSerializerContext
{
}
