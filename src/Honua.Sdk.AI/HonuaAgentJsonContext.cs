// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;
using Honua.Sdk.AI.Models;

namespace Honua.Sdk.AI;

internal sealed class QueryFeaturesPayload
{
    public string? ObjectIdFieldName { get; init; }

    public int Count { get; init; }

    public bool ExceededTransferLimit { get; init; }

    public long? TotalCount { get; init; }

    public long? NextOffset { get; init; }

    public required IReadOnlyList<FeatureItemPayload> Features { get; init; }
}

internal sealed class FeatureItemPayload
{
    public IReadOnlyDictionary<string, JsonElement>? Attributes { get; init; }

    public JsonElement? Geometry { get; init; }
}

internal sealed class OmittedResponsePayload
{
    public bool? IsError { get; init; }

    public bool ResponseOmitted { get; init; }

    public required string Message { get; init; }

    public string? JobId { get; init; }

    public string? Status { get; init; }
}

internal sealed class LayerInfoPayload
{
    public int Id { get; init; }

    public string? Name { get; init; }

    public string? Description { get; init; }

    public string? GeometryType { get; init; }

    public string? ObjectIdField { get; init; }

    public int? MaxRecordCount { get; init; }

    public string? SpatialReference { get; init; }

    public string? Capabilities { get; init; }

    public IReadOnlyList<LayerFieldPayload> Fields { get; init; } = [];
}

internal sealed class LayerFieldPayload
{
    public string Name { get; init; } = string.Empty;

    public string Type { get; init; } = string.Empty;

    public string? Alias { get; init; }

    public bool? Nullable { get; init; }
}

internal sealed class SceneListPayload
{
    public required IReadOnlyList<SceneSummaryPayload> Scenes { get; init; }
}

internal sealed class SceneSummaryPayload
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public string? Description { get; init; }

    public IReadOnlyList<string> Capabilities { get; init; } = [];

    public IReadOnlyList<string> Attribution { get; init; } = [];

    public DateTimeOffset? UpdatedAt { get; init; }
}

internal sealed class SceneResolutionPayload
{
    public required string SceneId { get; init; }

    public string? TilesetUrl { get; init; }

    public string? TerrainUrl { get; init; }

    public IReadOnlyList<string> Capabilities { get; init; } = [];

    public IReadOnlyList<SceneEndpointPayload> Endpoints { get; init; } = [];
}

internal sealed class SceneEndpointPayload
{
    public string? Kind { get; init; }

    public string? Format { get; init; }

    public string? Url { get; init; }

    public string? MediaType { get; init; }

    public bool RequiresAuthentication { get; init; }
}

internal sealed class PortalSearchPayload
{
    public required string Query { get; init; }

    public int Total { get; init; }

    public int Start { get; init; }

    public int Num { get; init; }

    public int NextStart { get; init; }

    public required IReadOnlyList<PortalSearchEntryPayload> Results { get; init; }
}

internal sealed class PortalSearchEntryPayload
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    public required string Type { get; init; }

    public required string Owner { get; init; }

    public required string Access { get; init; }

    public string? Url { get; init; }

    public string? Snippet { get; init; }

    public string? ServiceName { get; init; }

    public int? LayerId { get; init; }

    public IReadOnlyList<string> Tags { get; init; } = [];
}

internal sealed class ProcessListPayload
{
    public required IReadOnlyList<ProcessSummaryPayload> Processes { get; init; }
}

internal sealed class ProcessSummaryPayload
{
    public required string Id { get; init; }

    public string? Title { get; init; }

    public string? Description { get; init; }

    public string? Version { get; init; }
}

internal sealed class ProcessExecutePayload
{
    public required string ProcessId { get; init; }

    public string? JobId { get; init; }

    public string? Status { get; init; }

    public string? MediaType { get; init; }

    public IReadOnlyDictionary<string, JsonElement>? Outputs { get; init; }

    public int? RawContentBytes { get; init; }
}

internal sealed class AdminDiagnosticsPayload
{
    public string? OperateStatus { get; init; }

    public IReadOnlyList<string>? OperateReasons { get; init; }

    public string? OverallHealthStatus { get; init; }

    public int? ActiveFindingsCount { get; init; }

    public IReadOnlyList<AdminFindingSummaryPayload>? Findings { get; init; }

    public IReadOnlyList<AdminRecentErrorPayload>? RecentErrors { get; init; }
}

internal sealed class AdminFindingSummaryPayload
{
    public required string Id { get; init; }

    public required string Rule { get; init; }

    public required string Severity { get; init; }

    public required string Title { get; init; }
}

internal sealed class AdminRecentErrorPayload
{
    public DateTimeOffset Timestamp { get; init; }

    public string CorrelationId { get; init; } = string.Empty;

    public string Path { get; init; } = string.Empty;

    public int StatusCode { get; init; }
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(HonuaToolResult))]
[JsonSerializable(typeof(HonuaToolErrorDetail))]
[JsonSerializable(typeof(HonuaToolFieldError))]
[JsonSerializable(typeof(HonuaToolResultMetadata))]
[JsonSerializable(typeof(McpToolWireModel))]
[JsonSerializable(typeof(OpenAiToolWireModel))]
[JsonSerializable(typeof(AnthropicToolWireModel))]
[JsonSerializable(typeof(QueryFeaturesPayload))]
[JsonSerializable(typeof(LayerInfoPayload))]
[JsonSerializable(typeof(OmittedResponsePayload))]
[JsonSerializable(typeof(SceneListPayload))]
[JsonSerializable(typeof(SceneResolutionPayload))]
[JsonSerializable(typeof(PortalSearchPayload))]
[JsonSerializable(typeof(ProcessListPayload))]
[JsonSerializable(typeof(ProcessExecutePayload))]
[JsonSerializable(typeof(AdminDiagnosticsPayload))]
internal sealed partial class HonuaAgentJsonContext : JsonSerializerContext;
