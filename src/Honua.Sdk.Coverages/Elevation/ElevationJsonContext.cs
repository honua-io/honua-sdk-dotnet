// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Honua.Sdk.Coverages.Elevation;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(ElevationValueResponse))]
[JsonSerializable(typeof(ElevationProfileResponse))]
internal sealed partial class ElevationJsonContext : JsonSerializerContext
{
}
