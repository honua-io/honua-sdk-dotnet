// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;
using Honua.Sdk.OgcFeatures.OData.Models;

namespace Honua.Sdk.OgcFeatures.OData;

internal sealed class ODataServiceDocumentWire
{
    [JsonPropertyName("@odata.context")]
    public string? Context { get; set; }

    [JsonPropertyName("value")]
    public List<ODataEntitySetInfo>? Value { get; set; }
}

internal sealed class ODataErrorEnvelopeWire
{
    [JsonPropertyName("error")]
    public ODataErrorDetailWire? Error { get; set; }
}

internal sealed class ODataErrorDetailWire
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }
}

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(ODataServiceDocumentWire))]
[JsonSerializable(typeof(ODataEntitySetInfo))]
[JsonSerializable(typeof(ODataErrorEnvelopeWire))]
[JsonSerializable(typeof(ODataErrorDetailWire))]
[JsonSerializable(typeof(JsonElement))]
internal sealed partial class ODataJsonContext : JsonSerializerContext
{
}
