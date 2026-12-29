// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using System.Text.Json;

namespace Honua.Sdk.AI.Mcp;

/// <summary>An MCP request that failed, or a JSON-RPC error the server returned.</summary>
public sealed class HonuaMcpException : HonuaHttpException
{
    /// <summary>Creates an exception with a default message.</summary>
    public HonuaMcpException()
        : base("MCP request failed.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public HonuaMcpException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    public HonuaMcpException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates an exception with a message and everything known about the failed request.</summary>
    public HonuaMcpException(string message, HonuaHttpFailure failure)
        : base(message, failure)
    {
    }

    /// <summary>JSON-RPC 2.0 error code returned by the MCP server, when present.</summary>
    public int? JsonRpcErrorCode { get; init; }

    /// <summary>JSON-RPC error data payload, when present.</summary>
    public JsonElement? ErrorData { get; init; }
}
