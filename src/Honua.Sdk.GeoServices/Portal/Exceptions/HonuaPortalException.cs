// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.GeoServices.Portal.Exceptions;

/// <summary>A portal request that failed.</summary>
public sealed class HonuaPortalException : HonuaHttpException
{
    /// <summary>Creates an exception with a default message.</summary>
    public HonuaPortalException()
        : base("Portal request failed.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public HonuaPortalException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    public HonuaPortalException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates an exception with a message and everything known about the failed request.</summary>
    public HonuaPortalException(string message, HonuaHttpFailure failure)
        : base(message, failure)
    {
    }

    /// <summary>Error code from the portal error envelope, when present.</summary>
    public int? PortalErrorCode { get; init; }

    /// <summary>Detail lines from the portal error envelope, when present.</summary>
    public IReadOnlyList<string>? Details { get; init; }
}
