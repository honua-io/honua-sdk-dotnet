// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Admin.Exceptions;

/// <summary>An Admin operation that the server answered without a usable result.</summary>
public sealed class HonuaAdminOperationException : HonuaHttpException
{
    /// <summary>Creates an exception with a default message.</summary>
    public HonuaAdminOperationException()
        : this("Honua Admin operation failed.")
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public HonuaAdminOperationException(string message)
        : this(message, HonuaHttpFailure.InvalidResponse())
    {
    }

    /// <summary>Creates an exception with a message and its cause.</summary>
    public HonuaAdminOperationException(string message, Exception innerException)
        : this(message, HonuaHttpFailure.InvalidResponse(innerException: innerException))
    {
    }

    /// <summary>Creates an exception with a message and everything known about the failed request.</summary>
    public HonuaAdminOperationException(string message, HonuaHttpFailure failure)
        : base(message, failure)
    {
    }

    /// <summary>Creates an exception for an operation whose answer was not usable.</summary>
    public HonuaAdminOperationException(string message, string operation)
        : this(message, HonuaHttpFailure.InvalidResponse())
    {
        Operation = operation;
    }

    /// <summary>Creates an exception for an operation whose answer was not usable, with its cause.</summary>
    public HonuaAdminOperationException(string message, string operation, Exception innerException)
        : this(message, innerException)
    {
        Operation = operation;
    }

    /// <summary>Name of the operation that failed.</summary>
    public string? Operation { get; init; }

    internal static HonuaAdminOperationException ForWrite(string message, string operation) =>
        new(message, HonuaHttpFailure.InvalidResponse().WithUnknownWriteOutcome()) { Operation = operation };

    internal static HonuaAdminOperationException Failed(string message, string operation) =>
        new(message, HonuaHttpFailure.FromClient(HonuaFailureKind.Server, "job_failed")) { Operation = operation };

    internal static HonuaAdminOperationException Cancelled(string message, string operation) =>
        new(message, HonuaHttpFailure.FromClient(HonuaFailureKind.Conflict, "job_cancelled")) { Operation = operation };

    internal static HonuaAdminOperationException WaitExpired(string message, Exception innerException) =>
        new(
            $"{message} The server job may still be running.",
            HonuaHttpFailure.FromClient(HonuaFailureKind.Timeout, "wait_timeout").WithUnknownWriteOutcome() with { InnerException = innerException });
}
