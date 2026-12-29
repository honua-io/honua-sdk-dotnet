// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Grpc.Core;

namespace Honua.Sdk.Grpc;

/// <summary>
/// Exception thrown when a gRPC call to the Honua server fails.
/// </summary>
public sealed class HonuaGrpcException : Honua.Sdk.Abstractions.HonuaException
{
    /// <summary>
    /// Creates a new gRPC exception.
    /// </summary>
    public HonuaGrpcException()
        : this(StatusCode.Unknown, "gRPC request failed.")
    {
    }

    /// <summary>
    /// Creates a new gRPC exception.
    /// </summary>
    public HonuaGrpcException(string message)
        : this(StatusCode.Unknown, message)
    {
    }

    /// <summary>
    /// Creates a new gRPC exception.
    /// </summary>
    public HonuaGrpcException(string message, Exception innerException)
        : this(StatusCode.Unknown, message, innerException)
    {
    }

    /// <summary>
    /// The gRPC status code.
    /// </summary>
    public StatusCode StatusCode { get; }

    /// <inheritdoc />
    public override Honua.Sdk.Abstractions.HonuaFailureReceipt? FailureReceipt { get; }

    /// <inheritdoc />
    /// <remarks>gRPC is not an HTTP transport, so no HTTP status is surfaced; use <see cref="StatusCode"/>.</remarks>
    public override int? HttpStatus => null;

    /// <inheritdoc />
    public override Honua.Sdk.Abstractions.HonuaProblemDetails? ProblemDetails =>
        new Honua.Sdk.Abstractions.HonuaProblemDetails
        {
            Title = StatusCode.ToString(),
            Detail = Message,
        };

    /// <summary>
    /// Creates a new gRPC exception.
    /// </summary>
    public HonuaGrpcException(StatusCode statusCode, string message, Exception? innerException = null)
        : this(
            statusCode,
            message,
            innerException,
            Honua.Sdk.Abstractions.HonuaFailureReceiptFactory.FromGrpc((int)statusCode, null, null))
    {
    }

    internal HonuaGrpcException(
        StatusCode statusCode,
        string message,
        Exception? innerException,
        Honua.Sdk.Abstractions.HonuaFailureReceipt receipt)
        : base($"gRPC {statusCode}: {message}", innerException)
    {
        StatusCode = statusCode;
        FailureReceipt = receipt;
    }

    private HonuaGrpcException(HonuaGrpcException failure, Honua.Sdk.Abstractions.HonuaFailureReceipt receipt)
        : base(failure.Message, failure)
    {
        StatusCode = failure.StatusCode;
        FailureReceipt = receipt;
    }

    internal HonuaGrpcException AfterPossibleCommit()
        => new(this, FailureReceipt! with { WriteMayHaveCommitted = true });
}
