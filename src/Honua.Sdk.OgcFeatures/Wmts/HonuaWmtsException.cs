// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Net;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.OgcFeatures.Wmts;

/// <summary>Exception thrown when a WMTS endpoint returns an HTTP failure or OWS <c>ExceptionReport</c>.</summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "WMTS exceptions always carry HTTP status and optional OWS exception metadata.")]
public sealed class HonuaWmtsException : HonuaException
{
    private readonly HonuaFailureReceipt _failureReceipt;

    /// <summary>Initializes a new <see cref="HonuaWmtsException"/> with default error metadata.</summary>
    public HonuaWmtsException()
        : this(HttpStatusCode.InternalServerError, "WMTS request failed.")
    {
    }

    /// <summary>Initializes a new <see cref="HonuaWmtsException"/>.</summary>
    public HonuaWmtsException(
        HttpStatusCode statusCode,
        string message,
        string? exceptionCode = null,
        string? locator = null,
        string? responseBody = null,
        HonuaFailureReceipt? failureReceipt = null)
        : base(message)
    {
        StatusCode = statusCode;
        ExceptionCode = exceptionCode;
        Locator = locator;
        ResponseBody = responseBody;
        _failureReceipt = failureReceipt
            ?? HonuaFailureReceiptFactory.FromOwsStatus((int)statusCode, responseBody, exceptionCode);
    }

    /// <summary>HTTP status code returned by the WMTS endpoint.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>Normalized HTTP status code.</summary>
    public override int? HttpStatus => (int)StatusCode;

    /// <summary>OWS <c>Exception/@exceptionCode</c> value, when present.</summary>
    public string? ExceptionCode { get; }

    /// <summary>OWS <c>Exception/@locator</c> value, when present.</summary>
    public string? Locator { get; }

    /// <summary>Raw response body returned by the server, when available.</summary>
    public string? ResponseBody { get; }

    /// <summary>Normalized failure receipt captured from the response.</summary>
    public override HonuaFailureReceipt? FailureReceipt => _failureReceipt;
}
