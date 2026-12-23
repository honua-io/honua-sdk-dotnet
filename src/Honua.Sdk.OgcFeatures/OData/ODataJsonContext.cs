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

internal sealed class ODataBatchRequestWire
{
    [JsonPropertyName("requests")]
    public required IReadOnlyList<ODataBatchOperationWire> Requests { get; init; }
}

internal sealed class ODataBatchOperationWire
{
    [JsonPropertyName("id")]
    public required string Id { get; init; }

    [JsonPropertyName("method")]
    public required string Method { get; init; }

    [JsonPropertyName("url")]
    public required string Url { get; init; }

    [JsonPropertyName("headers")]
    public required Dictionary<string, string> Headers { get; init; }
}

internal sealed class ODataBatchResponseWire
{
    [JsonPropertyName("responses")]
    public List<ODataBatchAnswerWire>? Responses { get; set; }
}

internal sealed class ODataBatchAnswerWire
{
    [JsonPropertyName("id")]
    public string? Id { get; set; }

    [JsonPropertyName("status")]
    public int Status { get; set; }

    [JsonPropertyName("headers")]
    public Dictionary<string, string>? Headers { get; set; }

    [JsonPropertyName("body")]
    public JsonElement? Body { get; set; }
}

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true)]
[JsonSerializable(typeof(ODataServiceDocumentWire))]
[JsonSerializable(typeof(ODataEntitySetInfo))]
[JsonSerializable(typeof(ODataErrorEnvelopeWire))]
[JsonSerializable(typeof(ODataErrorDetailWire))]
[JsonSerializable(typeof(ODataBatchRequestWire))]
[JsonSerializable(typeof(ODataBatchResponseWire))]
[JsonSerializable(typeof(JsonElement))]
internal sealed partial class ODataJsonContext : JsonSerializerContext
{
}
