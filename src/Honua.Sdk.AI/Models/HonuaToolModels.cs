// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;
using Honua.Sdk.AI.Safety;

namespace Honua.Sdk.AI.Models;

/// <summary>Canonical JSON-Schema definition for one Honua agent tool.</summary>
public sealed record HonuaToolSpec
{
    /// <summary>Canonical tool name shared across Honua SDKs (for example <c>honua_query_features</c>).</summary>
    public required string Name { get; init; }

    /// <summary>Short operator-facing display title.</summary>
    public required string Title { get; init; }

    /// <summary>Description provided to AI models and MCP hosts.</summary>
    public required string Description { get; init; }

    /// <summary>Side-effect category enforced by <see cref="HonuaAgentSafetyPolicy"/>.</summary>
    public required HonuaToolEffect Effect { get; init; }

    /// <summary>JSON Schema document describing the tool's input arguments.</summary>
    public required JsonElement InputSchema { get; init; }

    /// <summary>Indicates whether the tool performs a state mutation or submits a compute job.</summary>
    public bool IsMutating { get; init; }

    /// <summary>Names of the <see cref="HonuaAgentClients"/> properties that can serve the tool; at least one must be set for the tool to be listed.</summary>
    public IReadOnlyList<string> RequiredClients { get; init; } = [];

    /// <summary>Discovery tags categorizing the tool.</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>Exports this tool specification in Model Context Protocol (MCP) JSON format.</summary>
    public JsonElement ToMcpTool() => JsonSerializer.SerializeToElement(
        new McpToolWireModel
        {
            Name = Name,
            Title = Title,
            Description = Description,
            InputSchema = InputSchema,
            Annotations = new McpToolAnnotationsWireModel
            {
                ReadOnlyHint = !IsMutating && Effect == HonuaToolEffect.Read,
                DestructiveHint = IsMutating,
            },
        },
        HonuaAgentJsonContext.Default.McpToolWireModel);

    /// <summary>Exports this tool specification in OpenAI function-calling JSON format.</summary>
    public JsonElement ToOpenAiTool() => JsonSerializer.SerializeToElement(
        new OpenAiToolWireModel
        {
            Type = "function",
            Function = new OpenAiFunctionWireModel
            {
                Name = Name,
                Description = Description,
                Parameters = InputSchema,
            },
        },
        HonuaAgentJsonContext.Default.OpenAiToolWireModel);

    /// <summary>Exports this tool specification in Anthropic tool-use JSON format.</summary>
    public JsonElement ToAnthropicTool() => JsonSerializer.SerializeToElement(
        new AnthropicToolWireModel
        {
            Name = Name,
            Description = Description,
            InputSchema = InputSchema,
        },
        HonuaAgentJsonContext.Default.AnthropicToolWireModel);
}

/// <summary>One field- or item-addressable validation failure serialized inside <see cref="HonuaToolErrorDetail"/>.</summary>
public sealed record HonuaToolFieldError
{
    /// <summary>Stable item-level machine code.</summary>
    public string? Code { get; init; }

    /// <summary>Optional severity reported by the server.</summary>
    public string? Severity { get; init; }

    /// <summary>JSON Pointer or protocol-native field path.</summary>
    public string? Path { get; init; }

    /// <summary>Stable field identifier, when supplied.</summary>
    public string? FieldId { get; init; }

    /// <summary>Batch item index, when supplied.</summary>
    public int? ItemIndex { get; init; }

    /// <summary>Human-readable item detail.</summary>
    public string? Message { get; init; }
}

/// <summary>Machine-readable error envelope serialized from <see cref="Abstractions.HonuaFailureReceipt"/> without raw stack traces.</summary>
public sealed record HonuaToolErrorDetail
{
    /// <summary>Stable machine-readable error code.</summary>
    public required string Code { get; init; }

    /// <summary>Normalized failure category (for example <c>safety</c>, <c>validation</c>, <c>throttled</c>).</summary>
    public required string Kind { get; init; }

    /// <summary>Sanitized human-readable failure message.</summary>
    public required string Message { get; init; }

    /// <summary>Indicates whether the failure is safe to retry.</summary>
    public required bool Retryable { get; init; }

    /// <summary>Actionable recovery guidance for the calling model or host.</summary>
    public required string Guidance { get; init; }

    /// <summary>HTTP transport status code, when available.</summary>
    public int? TransportStatus { get; init; }

    /// <summary>Server-declared retry delay in seconds, when known.</summary>
    public double? RetryAfterSeconds { get; init; }

    /// <summary>Server correlation identifier, when available.</summary>
    public string? CorrelationId { get; init; }

    /// <summary>Structured field-level validation failures, when present.</summary>
    public IReadOnlyList<HonuaToolFieldError>? FieldErrors { get; init; }
}

/// <summary>Response budget and truncation metadata attached to successful <see cref="HonuaToolResult"/> envelopes.</summary>
public sealed record HonuaToolResultMetadata
{
    /// <summary>Serialized UTF-8 byte length of <see cref="HonuaToolResult.Data"/>.</summary>
    public int ResponseBytes { get; init; }

    /// <summary>True when the requested limit was lowered to <see cref="HonuaAgentSafetyPolicy.MaxFeatures"/>, or more rows exist than the caller asked for and got.</summary>
    public bool? Truncated { get; init; }

    /// <summary>The row limit that was applied, when <see cref="Truncated"/> is true. For a tool with several lists it is the limit of the first list that was cut.</summary>
    public int? AppliedLimit { get; init; }

    /// <summary>The limit of each list that was cut, by the name of the list, for a tool that returns several lists.</summary>
    public IReadOnlyDictionary<string, int>? AppliedLimits { get; init; }
}

/// <summary>Deterministic JSON-serializable envelope returned by every <see cref="HonuaAgentToolkit"/> invocation.</summary>
public sealed record HonuaToolResult
{
    /// <summary>Canonical name of the invoked tool.</summary>
    public required string Tool { get; init; }

    /// <summary>Indicates whether the tool executed successfully.</summary>
    public required bool Ok { get; init; }

    /// <summary>JSON result payload, with data names and values unchanged, when <see cref="Ok"/> is true.</summary>
    public JsonElement? Data { get; init; }

    /// <summary>Structured failure receipt envelope when <see cref="Ok"/> is false.</summary>
    public HonuaToolErrorDetail? Error { get; init; }

    /// <summary>Response budget and truncation metadata, when available.</summary>
    public HonuaToolResultMetadata? Metadata { get; init; }

    /// <summary>Serializes this tool result to deterministic JSON using source-generated metadata.</summary>
    public string ToJson()
        => JsonSerializer.Serialize(this, HonuaAgentJsonContext.Default.HonuaToolResult);

    /// <summary>Serializes this tool result to a cloned <see cref="JsonElement"/> using source-generated metadata.</summary>
    public JsonElement ToJsonElement()
        => JsonSerializer.SerializeToElement(this, HonuaAgentJsonContext.Default.HonuaToolResult);
}

internal sealed class McpToolWireModel
{
    public required string Name { get; init; }

    public required string Title { get; init; }

    public required string Description { get; init; }

    public required JsonElement InputSchema { get; init; }

    public required McpToolAnnotationsWireModel Annotations { get; init; }
}

internal sealed class McpToolAnnotationsWireModel
{
    public required bool ReadOnlyHint { get; init; }

    public required bool DestructiveHint { get; init; }
}

internal sealed class OpenAiToolWireModel
{
    public required string Type { get; init; }

    public required OpenAiFunctionWireModel Function { get; init; }
}

internal sealed class OpenAiFunctionWireModel
{
    public required string Name { get; init; }

    public required string Description { get; init; }

    public required JsonElement Parameters { get; init; }
}

internal sealed class AnthropicToolWireModel
{
    public required string Name { get; init; }

    public required string Description { get; init; }

    [JsonPropertyName("input_schema")]
    public required JsonElement InputSchema { get; init; }
}
