// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Honua.Sdk.OgcFeatures.SensorThings.Models;

namespace Honua.Sdk.OgcFeatures.SensorThings;

[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(StaServiceDocument))]
[JsonSerializable(typeof(StaEntitySet<StaThing>))]
[JsonSerializable(typeof(StaThing))]
[JsonSerializable(typeof(StaEntitySet<StaSensor>))]
[JsonSerializable(typeof(StaSensor))]
[JsonSerializable(typeof(StaEntitySet<StaObservedProperty>))]
[JsonSerializable(typeof(StaObservedProperty))]
[JsonSerializable(typeof(StaEntitySet<StaDatastream>))]
[JsonSerializable(typeof(StaDatastream))]
[JsonSerializable(typeof(StaEntitySet<StaObservation>))]
[JsonSerializable(typeof(StaObservation))]
[JsonSerializable(typeof(StaObservationCreate))]
[JsonSerializable(typeof(StaObservationBulkCreate))]
[JsonSerializable(typeof(StaObservationBulkResult))]
[JsonSerializable(typeof(StaDatastreamCreate))]
internal sealed partial class SensorThingsJsonContext : JsonSerializerContext
{
}
