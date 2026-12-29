// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions;

/// <summary>A WFS, WMS, WMTS or WCS request that failed.</summary>
public sealed class HonuaOwsException : HonuaHttpException
{
    /// <summary>Creates an exception with a default message.</summary>
    public HonuaOwsException()
        : base("OGC web service request failed.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public HonuaOwsException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    public HonuaOwsException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates an exception with a message and everything known about the failed request.</summary>
    public HonuaOwsException(string message, HonuaHttpFailure failure)
        : base(message, failure)
    {
    }

    /// <summary>OGC exception code from the exception report, when present.</summary>
    public string? ExceptionCode { get; init; }

    /// <summary>Request parameter the exception report points at, when present.</summary>
    public string? Locator { get; init; }
}
