// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.AI.Mcp;

/// <summary>Exception thrown when an MCP Streamable-HTTP endpoint returns an HTTP failure or JSON-RPC error object.</summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "MCP exceptions carry HTTP status and/or JSON-RPC error metadata.")]
public sealed class HonuaMcpException : HonuaException
{
    private readonly HonuaFailureReceipt _failureReceipt;

    /// <summary>Initializes a new <see cref="HonuaMcpException"/> with default error metadata.</summary>
    public HonuaMcpException()
        : this("MCP request failed.")
    {
    }

    /// <summary>Initializes a new <see cref="HonuaMcpException"/>.</summary>
    public HonuaMcpException(
        string message,
        HttpStatusCode? statusCode = null,
        int? jsonRpcErrorCode = null,
        JsonElement? errorData = null,
        HonuaFailureReceipt? failureReceipt = null)
        : base(message)
    {
        StatusCode = statusCode;
        JsonRpcErrorCode = jsonRpcErrorCode;
        ErrorData = errorData;
        var code = jsonRpcErrorCode?.ToString(CultureInfo.InvariantCulture);
        _failureReceipt = failureReceipt
            ?? (statusCode.HasValue
                ? HonuaFailureReceiptFactory.FromHttpStatus((int)statusCode.Value, body: null, protocolCode: code)
                : HonuaFailureReceiptFactory.FromClientFailure(HonuaFailureKind.Unknown, code ?? "mcp_error"));
    }

    /// <summary>HTTP status code returned by the MCP endpoint, when available.</summary>
    public HttpStatusCode? StatusCode { get; }

    /// <summary>Normalized HTTP status code.</summary>
    public override int? HttpStatus => StatusCode is { } code ? (int)code : null;

    /// <summary>JSON-RPC 2.0 error code returned by the MCP server, when present.</summary>
    public int? JsonRpcErrorCode { get; }

    /// <summary>Optional JSON-RPC error <c>data</c> payload.</summary>
    public JsonElement? ErrorData { get; }

    /// <summary>Normalized machine failure receipt.</summary>
    public override HonuaFailureReceipt? FailureReceipt => _failureReceipt;
}
