// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.GeoServices.FeatureServer.Exceptions;

/// <summary>A GeoServices REST request that failed.</summary>
public sealed class HonuaFeatureServerException : HonuaHttpException
{
    /// <summary>Creates an exception with a default message.</summary>
    public HonuaFeatureServerException()
        : base("GeoServices request failed.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public HonuaFeatureServerException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    public HonuaFeatureServerException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates an exception with a message and everything known about the failed request.</summary>
    public HonuaFeatureServerException(string message, HonuaHttpFailure failure)
        : base(message, failure)
    {
    }

    /// <summary>Error code from the GeoServices error envelope, when present.</summary>
    public int? GeoServicesErrorCode { get; init; }

    /// <summary>Detail lines from the GeoServices error envelope, when present.</summary>
    public IReadOnlyList<string>? Details { get; init; }
}
