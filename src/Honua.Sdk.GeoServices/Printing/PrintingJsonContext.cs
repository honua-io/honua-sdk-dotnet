// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.GeoServices.Printing;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PrintMapDefinition))]
[JsonSerializable(typeof(PrintMapOptions))]
[JsonSerializable(typeof(PrintMapExtent))]
[JsonSerializable(typeof(PrintSpatialReference))]
[JsonSerializable(typeof(PrintOperationalLayer))]
[JsonSerializable(typeof(IReadOnlyList<PrintOperationalLayer>))]
[JsonSerializable(typeof(PrintExportOptions))]
[JsonSerializable(typeof(IReadOnlyList<int>))]
[JsonSerializable(typeof(PrintLayoutOptions))]
[JsonSerializable(typeof(PrintServiceInfo))]
[JsonSerializable(typeof(PrintServiceParameterInfo))]
[JsonSerializable(typeof(IReadOnlyList<PrintServiceParameterInfo>))]
[JsonSerializable(typeof(PrintLayoutTemplateInfo))]
[JsonSerializable(typeof(PrintLayoutTemplateOptions))]
[JsonSerializable(typeof(PrintLayoutElementInfo))]
[JsonSerializable(typeof(PrintJobMessage))]
[JsonSerializable(typeof(PrintJobSubmission))]
[JsonSerializable(typeof(PrintTemplatesWireResponse))]
[JsonSerializable(typeof(PrintTemplatesWireResult))]
[JsonSerializable(typeof(PrintExecuteWireResponse))]
[JsonSerializable(typeof(PrintResultWire))]
[JsonSerializable(typeof(PrintResultValueWire))]
[JsonSerializable(typeof(PrintJobStatusWireResponse))]
[JsonSerializable(typeof(PrintJobResultRefWire))]
[JsonSerializable(typeof(JsonElement))]
internal sealed partial class PrintingJsonContext : JsonSerializerContext;

internal sealed class PrintTemplatesWireResponse
{
    [JsonPropertyName("results")]
    public PrintTemplatesWireResult[]? Results { get; init; }
}

internal sealed class PrintTemplatesWireResult
{
    [JsonPropertyName("paramName")]
    public string? ParamName { get; init; }

    [JsonPropertyName("dataType")]
    public string? DataType { get; init; }

    [JsonPropertyName("value")]
    public PrintLayoutTemplateInfo[]? Value { get; init; }
}

internal sealed class PrintExecuteWireResponse
{
    [JsonPropertyName("results")]
    public PrintResultWire[]? Results { get; init; }

    [JsonPropertyName("messages")]
    public PrintJobMessage[]? Messages { get; init; }
}

internal sealed class PrintResultWire
{
    [JsonPropertyName("paramName")]
    public string? ParamName { get; init; }

    [JsonPropertyName("dataType")]
    public string? DataType { get; init; }

    [JsonPropertyName("value")]
    public PrintResultValueWire? Value { get; init; }
}

internal sealed class PrintResultValueWire
{
    [JsonPropertyName("url")]
    public string? Url { get; init; }
}

internal sealed class PrintJobStatusWireResponse
{
    [JsonPropertyName("jobId")]
    public string? JobId { get; init; }

    [JsonPropertyName("jobStatus")]
    public string? JobStatus { get; init; }

    [JsonPropertyName("messages")]
    public PrintJobMessage[]? Messages { get; init; }

    [JsonPropertyName("results")]
    public Dictionary<string, PrintJobResultRefWire>? Results { get; init; }
}

internal sealed class PrintJobResultRefWire
{
    [JsonPropertyName("paramUrl")]
    public string? ParamUrl { get; init; }
}
