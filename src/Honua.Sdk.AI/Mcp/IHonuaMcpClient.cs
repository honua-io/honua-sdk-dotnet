// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Honua.Sdk.AI.Mcp;

/// <summary>AOT-safe Streamable-HTTP JSON-RPC 2.0 client for consuming MCP servers (including Honua Server <c>/mcp</c> and <c>@honua/mcp-server</c>).</summary>
public interface IHonuaMcpClient
{
    /// <summary>Active <c>Mcp-Session-Id</c> negotiated during <see cref="InitializeAsync"/>, when present.</summary>
    string? SessionId { get; }

    /// <summary>Performs the MCP <c>initialize</c> handshake and sends <c>notifications/initialized</c>.</summary>
    Task<McpInitializeResult> InitializeAsync(
        McpInitializeRequest? request = null,
        CancellationToken cancellationToken = default);

    /// <summary>Lists tools exposed by the remote MCP server via <c>tools/list</c>.</summary>
    Task<McpListToolsResult> ListToolsAsync(
        string? cursor = null,
        CancellationToken cancellationToken = default);

    /// <summary>Invokes a remote MCP tool via <c>tools/call</c>.</summary>
    Task<McpCallToolResult> CallToolAsync(
        string name,
        JsonElement? arguments = null,
        CancellationToken cancellationToken = default);

    /// <summary>Lists resources exposed by the remote MCP server via <c>resources/list</c>.</summary>
    Task<McpListResourcesResult> ListResourcesAsync(
        string? cursor = null,
        CancellationToken cancellationToken = default);

    /// <summary>Reads a remote MCP resource by URI via <c>resources/read</c>.</summary>
    [SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "MCP resource URIs preserve exact wire strings across custom schemes.")]
    Task<McpReadResourceResult> ReadResourceAsync(
        string uri,
        CancellationToken cancellationToken = default);

    /// <summary>Terminates the active Streamable-HTTP MCP session via HTTP <c>DELETE</c>, when a session ID is present.</summary>
    Task TerminateSessionAsync(CancellationToken cancellationToken = default);
}
