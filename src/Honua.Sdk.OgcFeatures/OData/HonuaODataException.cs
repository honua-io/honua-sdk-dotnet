// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.OgcFeatures.OData;

/// <summary>An OData v4 request that failed.</summary>
public sealed class HonuaODataException : HonuaHttpException
{
    /// <summary>Creates an exception with a default message.</summary>
    public HonuaODataException()
        : base("OData request failed.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public HonuaODataException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    public HonuaODataException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates an exception with a message and everything known about the failed request.</summary>
    public HonuaODataException(string message, HonuaHttpFailure failure)
        : base(message, failure)
    {
    }

    /// <summary>OData error code from the server error envelope, when present.</summary>
    public string? ErrorCode { get; init; }
}
