// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Net;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.OgcFeatures.Wms;

/// <summary>Exception thrown when a WMS endpoint returns an HTTP failure or XML <c>ServiceExceptionReport</c>.</summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "WMS exceptions always carry HTTP status and optional OGC exception metadata.")]
public sealed class HonuaWmsException : HonuaException
{
    private readonly HonuaFailureReceipt _failureReceipt;

    /// <summary>Initializes a new <see cref="HonuaWmsException"/> with default error metadata.</summary>
    public HonuaWmsException()
        : this(HttpStatusCode.InternalServerError, "WMS request failed.")
    {
    }

    /// <summary>Initializes a new <see cref="HonuaWmsException"/>.</summary>
    public HonuaWmsException(
        HttpStatusCode statusCode,
        string message,
        string? exceptionCode = null,
        string? responseBody = null,
        HonuaFailureReceipt? failureReceipt = null)
        : base(message)
    {
        StatusCode = statusCode;
        ExceptionCode = exceptionCode;
        ResponseBody = responseBody;
        _failureReceipt = failureReceipt
            ?? HonuaFailureReceiptFactory.FromOwsStatus((int)statusCode, responseBody, exceptionCode);
    }

    /// <summary>HTTP status code returned by the WMS endpoint.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>Normalized HTTP status code.</summary>
    public override int? HttpStatus => (int)StatusCode;

    /// <summary>OGC WMS <c>ServiceException</c> code attribute, when present.</summary>
    public string? ExceptionCode { get; }

    /// <summary>Raw response body returned by the server, when available.</summary>
    public string? ResponseBody { get; }

    /// <summary>Normalized failure receipt captured from the response.</summary>
    public override HonuaFailureReceipt? FailureReceipt => _failureReceipt;
}
