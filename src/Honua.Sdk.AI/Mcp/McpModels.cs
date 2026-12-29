// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Honua.Sdk.AI.Mcp;

/// <summary>MCP client or server implementation identity.</summary>
public sealed record McpImplementationInfo
{
    /// <summary>Implementation name.</summary>
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>Implementation version string.</summary>
    [JsonPropertyName("version")]
    public required string Version { get; init; }

    /// <summary>Optional display title.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }
}

/// <summary>Optional overrides for the MCP <c>initialize</c> handshake.</summary>
public sealed record McpInitializeRequest
{
    /// <summary>Requested MCP protocol version (defaults to client option).</summary>
    public string? ProtocolVersion { get; init; }

    /// <summary>Optional client implementation metadata override.</summary>
    public McpImplementationInfo? ClientInfo { get; init; }

    /// <summary>Optional client capabilities JSON object (defaults to <c>{}</c>).</summary>
    public JsonElement? Capabilities { get; init; }
}

/// <summary>Result returned by the MCP <c>initialize</c> handshake.</summary>
public sealed record McpInitializeResult
{
    /// <summary>Negotiated MCP protocol version.</summary>
    [JsonPropertyName("protocolVersion")]
    public string? ProtocolVersion { get; init; }

    /// <summary>Server implementation identity.</summary>
    [JsonPropertyName("serverInfo")]
    public McpImplementationInfo? ServerInfo { get; init; }

    /// <summary>Server advertised capabilities JSON object.</summary>
    [JsonPropertyName("capabilities")]
    public JsonElement? Capabilities { get; init; }

    /// <summary>Optional server instructions for tool consumers.</summary>
    [JsonPropertyName("instructions")]
    public string? Instructions { get; init; }

    /// <summary>Assigned Streamable-HTTP <c>Mcp-Session-Id</c> header value, when present.</summary>
    [JsonIgnore]
    public string? SessionId { get; init; }
}

/// <summary>Tool descriptor returned by MCP <c>tools/list</c>.</summary>
public sealed record McpToolDefinition
{
    /// <summary>Unique MCP tool name.</summary>
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>Optional human-readable title.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    /// <summary>Optional tool description for model tool selection.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>JSON Schema describing accepted tool input arguments.</summary>
    [JsonPropertyName("inputSchema")]
    public JsonElement? InputSchema { get; init; }

    /// <summary>Optional JSON Schema describing structured tool outputs.</summary>
    [JsonPropertyName("outputSchema")]
    public JsonElement? OutputSchema { get; init; }

    /// <summary>Optional MCP tool annotations (readOnlyHint, destructiveHint, etc.).</summary>
    [JsonPropertyName("annotations")]
    public JsonElement? Annotations { get; init; }
}

/// <summary>Page of tools returned by MCP <c>tools/list</c>.</summary>
public sealed record McpListToolsResult
{
    /// <summary>Discovered MCP tools.</summary>
    [JsonPropertyName("tools")]
    public IReadOnlyList<McpToolDefinition> Tools { get; init; } = [];

    /// <summary>Opaque pagination cursor for fetching the next page, when present.</summary>
    [JsonPropertyName("nextCursor")]
    public string? NextCursor { get; init; }
}

/// <summary>Content block returned by MCP <c>tools/call</c>.</summary>
public sealed record McpContentBlock
{
    /// <summary>Content block type (for example <c>text</c>, <c>image</c>, <c>resource</c>).</summary>
    [JsonPropertyName("type")]
    public required string Type { get; init; }

    /// <summary>Text content when <see cref="Type"/> is <c>text</c>.</summary>
    [JsonPropertyName("text")]
    public string? Text { get; init; }

    /// <summary>Base64-encoded binary payload for image/audio blocks.</summary>
    [JsonPropertyName("data")]
    public string? Data { get; init; }

    /// <summary>MIME media type, when present.</summary>
    [JsonPropertyName("mimeType")]
    public string? MimeType { get; init; }

    /// <summary>Embedded resource object, when <see cref="Type"/> is <c>resource</c>.</summary>
    [JsonPropertyName("resource")]
    public JsonElement? Resource { get; init; }

    /// <summary>Address of a <c>resource_link</c> block, to pass to <see cref="IHonuaMcpClient.ReadResourceAsync"/>.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "MCP resource URIs preserve exact wire strings across custom schemes.")]
    [JsonPropertyName("uri")]
    public string? Uri { get; init; }

    /// <summary>Name of the linked resource.</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>Display title of the linked resource.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    /// <summary>Description of the linked resource.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Size of the linked resource in bytes, when known.</summary>
    [JsonPropertyName("size")]
    public long? Size { get; init; }
}

/// <summary>Result returned by MCP <c>tools/call</c>.</summary>
public sealed record McpCallToolResult
{
    /// <summary>Ordered content blocks produced by the tool.</summary>
    [JsonPropertyName("content")]
    public IReadOnlyList<McpContentBlock> Content { get; init; } = [];

    /// <summary>Optional structured JSON output matching the tool's output schema.</summary>
    [JsonPropertyName("structuredContent")]
    public JsonElement? StructuredContent { get; init; }

    /// <summary>Whether the tool execution reported a domain or execution error.</summary>
    [JsonPropertyName("isError")]
    public bool IsError { get; init; }
}

/// <summary>Resource descriptor returned by MCP <c>resources/list</c>.</summary>
public sealed record McpResourceDefinition
{
    /// <summary>Unique resource URI.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "MCP resource URIs preserve exact wire strings across custom schemes.")]
    [JsonPropertyName("uri")]
    public required string Uri { get; init; }

    /// <summary>Resource name.</summary>
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    /// <summary>Optional human-readable title.</summary>
    [JsonPropertyName("title")]
    public string? Title { get; init; }

    /// <summary>Optional resource description.</summary>
    [JsonPropertyName("description")]
    public string? Description { get; init; }

    /// <summary>Optional MIME type of the resource content.</summary>
    [JsonPropertyName("mimeType")]
    public string? MimeType { get; init; }

    /// <summary>Optional byte length of the resource.</summary>
    [JsonPropertyName("size")]
    public long? Size { get; init; }
}

/// <summary>Page of resources returned by MCP <c>resources/list</c>.</summary>
public sealed record McpListResourcesResult
{
    /// <summary>Discovered MCP resources.</summary>
    [JsonPropertyName("resources")]
    public IReadOnlyList<McpResourceDefinition> Resources { get; init; } = [];

    /// <summary>Opaque pagination cursor for fetching the next page, when present.</summary>
    [JsonPropertyName("nextCursor")]
    public string? NextCursor { get; init; }
}

/// <summary>Single resource payload entry returned by MCP <c>resources/read</c>.</summary>
public sealed record McpResourceContent
{
    /// <summary>Resource URI.</summary>
    [SuppressMessage("Design", "CA1056:URI-like properties should not be strings", Justification = "MCP resource URIs preserve exact wire strings across custom schemes.")]
    [JsonPropertyName("uri")]
    public required string Uri { get; init; }

    /// <summary>Optional MIME media type.</summary>
    [JsonPropertyName("mimeType")]
    public string? MimeType { get; init; }

    /// <summary>Text content when the resource is textual.</summary>
    [JsonPropertyName("text")]
    public string? Text { get; init; }

    /// <summary>Base64-encoded binary content when the resource is binary.</summary>
    [JsonPropertyName("blob")]
    public string? BlobBase64 { get; init; }
}

/// <summary>Result returned by MCP <c>resources/read</c>.</summary>
public sealed record McpReadResourceResult
{
    /// <summary>Resource content entries returned for the requested URI.</summary>
    [JsonPropertyName("contents")]
    public IReadOnlyList<McpResourceContent> Contents { get; init; } = [];
}

internal sealed record McpJsonRpcRequestEnvelope
{
    [JsonPropertyName("jsonrpc")]
    public string JsonRpc { get; init; } = "2.0";

    [JsonPropertyName("id")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? Id { get; init; }

    [JsonPropertyName("method")]
    public required string Method { get; init; }

    [JsonPropertyName("params")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Params { get; init; }
}

internal sealed record McpJsonRpcErrorPayload
{
    [JsonPropertyName("code")]
    public int Code { get; init; }

    [JsonPropertyName("message")]
    public string? Message { get; init; }

    [JsonPropertyName("data")]
    public JsonElement? Data { get; init; }
}

internal sealed record McpJsonRpcResponseEnvelope
{
    [JsonPropertyName("jsonrpc")]
    public string? JsonRpc { get; init; }

    [JsonPropertyName("id")]
    public JsonElement? Id { get; init; }

    [JsonPropertyName("result")]
    public JsonElement? Result { get; init; }

    [JsonPropertyName("error")]
    public McpJsonRpcErrorPayload? Error { get; init; }
}

internal sealed record McpInitializeParamsWire
{
    [JsonPropertyName("protocolVersion")]
    public required string ProtocolVersion { get; init; }

    [JsonPropertyName("capabilities")]
    public required JsonElement Capabilities { get; init; }

    [JsonPropertyName("clientInfo")]
    public required McpImplementationInfo ClientInfo { get; init; }
}

internal sealed record McpCursorParamsWire
{
    [JsonPropertyName("cursor")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Cursor { get; init; }
}

internal sealed record McpCallToolParamsWire
{
    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("arguments")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? Arguments { get; init; }
}

internal sealed record McpReadResourceParamsWire
{
    [JsonPropertyName("uri")]
    public required string Uri { get; init; }
}
