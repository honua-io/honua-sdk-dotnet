// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Net;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.OgcFeatures.Maps;

/// <summary>Exception thrown when an OGC API Maps endpoint returns an HTTP failure or invalid payload.</summary>
[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "OGC API Maps exceptions always carry HTTP status metadata.")]
public sealed class HonuaOgcMapsException : HonuaException
{
    private readonly HonuaFailureReceipt _failureReceipt;

    /// <summary>Initializes a new <see cref="HonuaOgcMapsException"/> with default error metadata.</summary>
    public HonuaOgcMapsException()
        : this(HttpStatusCode.InternalServerError, "OGC API Maps request failed.")
    {
    }

    /// <summary>Initializes a new <see cref="HonuaOgcMapsException"/>.</summary>
    public HonuaOgcMapsException(
        HttpStatusCode statusCode,
        string message,
        string? responseBody = null,
        HonuaFailureReceipt? failureReceipt = null)
        : base(message)
    {
        StatusCode = statusCode;
        ResponseBody = responseBody;
        _failureReceipt = failureReceipt
            ?? HonuaFailureReceiptFactory.FromHttpStatus((int)statusCode, responseBody);
    }

    /// <summary>HTTP status code returned by the OGC API Maps endpoint.</summary>
    public HttpStatusCode StatusCode { get; }

    /// <summary>Normalized HTTP status code.</summary>
    public override int? HttpStatus => (int)StatusCode;

    /// <summary>Raw response body returned by the server, when available.</summary>
    public string? ResponseBody { get; }

    /// <summary>Normalized failure receipt captured from the response.</summary>
    public override HonuaFailureReceipt? FailureReceipt => _failureReceipt;
}
