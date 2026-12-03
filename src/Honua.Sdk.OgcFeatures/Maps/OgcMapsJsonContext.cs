// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Honua.Sdk.OgcFeatures.Maps.Models;

namespace Honua.Sdk.OgcFeatures.Maps;

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(OgcMapsLandingPage))]
[JsonSerializable(typeof(OgcMapsConformance))]
[JsonSerializable(typeof(OgcMapsLink))]
internal sealed partial class OgcMapsJsonContext : JsonSerializerContext
{
}
