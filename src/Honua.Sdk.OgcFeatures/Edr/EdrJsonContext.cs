// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Honua.Sdk.OgcFeatures.Edr.Models;

namespace Honua.Sdk.OgcFeatures.Edr;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(EdrLandingPage))]
[JsonSerializable(typeof(EdrConformance))]
[JsonSerializable(typeof(EdrCollections))]
[JsonSerializable(typeof(EdrCollection))]
internal sealed partial class EdrJsonContext : JsonSerializerContext
{
}
