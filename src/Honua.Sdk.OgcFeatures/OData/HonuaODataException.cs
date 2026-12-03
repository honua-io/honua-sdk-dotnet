// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Net;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.OgcFeatures.OData;

/// <summary>Exception thrown when an OData v4 endpoint returns an HTTP failure or invalid payload.</summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "OData exceptions always carry HTTP status and optional OData error metadata.")]
public sealed class HonuaODataException : HonuaException
{
    private readonly HonuaFailureReceipt _failureReceipt;

    /// <summary>Initializes a new <see cref="HonuaODataException"/> with default error metadata.</summary>
    public HonuaODataException()
        : this(HttpStatusCode.InternalServerError, "OData request failed.")
    {
    }

    /// <summary>Initializes a new <see cref="HonuaODataException"/>.</summary>
    public HonuaODataException(
        HttpStatusCode statusCode,
        string message,
        string? errorCode = null,
        string? responseBody = null,
        HonuaFailureReceipt? failureReceipt = null)
        : base(message)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
        ResponseBody = responseBody;
        _failureReceipt = failureReceipt
            ?? HonuaFailureReceiptFactory.FromHttpStatus((int)statusCode, responseBody, errorCode);
    }

    /// <summary>HTTP status code returned by the OData endpoint.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>Normalized HTTP status code.</summary>
    public override int? HttpStatus => (int)StatusCode;

    /// <summary>OData error code from the server error envelope, when present.</summary>
    public string? ErrorCode { get; }

    /// <summary>Raw response body returned by the server, when available.</summary>
    public string? ResponseBody { get; }

    /// <summary>Normalized failure receipt captured from the response.</summary>
    public override HonuaFailureReceipt? FailureReceipt => _failureReceipt;
}
