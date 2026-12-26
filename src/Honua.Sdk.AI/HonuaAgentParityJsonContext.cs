// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.AI;

internal sealed class ServiceListPayload
{
    public required IReadOnlyList<ServiceEntryPayload> Services { get; init; }

    public IReadOnlyList<string>? Folders { get; init; }
}

internal sealed class ServiceEntryPayload
{
    public required string Name { get; init; }

    public required string Type { get; init; }
}

internal sealed class LayerListPayload
{
    public required string ServiceId { get; init; }

    public required IReadOnlyList<LayerSummaryEntryPayload> Layers { get; init; }

    public required IReadOnlyList<LayerSummaryEntryPayload> Tables { get; init; }
}

internal sealed class LayerSummaryEntryPayload
{
    public int Id { get; init; }

    public required string Name { get; init; }
}

internal sealed class LayerCountPayload
{
    public required string ServiceId { get; init; }

    public int LayerId { get; init; }

    public long Count { get; init; }
}

internal sealed class LayerStatisticsPayload
{
    public required string ServiceId { get; init; }

    public int LayerId { get; init; }

    public required IReadOnlyList<IReadOnlyDictionary<string, JsonElement>?> Rows { get; init; }
}

internal sealed class ProcessJobPayload
{
    public required string JobId { get; init; }

    public string? ProcessId { get; init; }

    public required string Status { get; init; }

    public string? Detail { get; init; }

    public string? NextStep { get; init; }

    public IReadOnlyDictionary<string, JsonElement>? Outputs { get; init; }
}

internal sealed class OutStatisticWireModel
{
    [JsonPropertyName("statisticType")]
    public required string StatisticType { get; init; }

    [JsonPropertyName("onStatisticField")]
    public required string OnStatisticField { get; init; }

    [JsonPropertyName("outStatisticFieldName")]
    public string? OutStatisticFieldName { get; init; }
}

[JsonSerializable(typeof(ServiceListPayload))]
[JsonSerializable(typeof(LayerListPayload))]
[JsonSerializable(typeof(LayerCountPayload))]
[JsonSerializable(typeof(LayerStatisticsPayload))]
[JsonSerializable(typeof(ProcessJobPayload))]
[JsonSerializable(typeof(OutStatisticWireModel[]))]
internal sealed partial class HonuaAgentJsonContext;
