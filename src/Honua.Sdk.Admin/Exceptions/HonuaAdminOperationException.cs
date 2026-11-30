// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Admin.Exceptions;

/// <summary>
/// Exception thrown when a Honua Admin operation fails at the application level.
/// </summary>
public sealed class HonuaAdminOperationException : Honua.Sdk.Abstractions.HonuaException
{
    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaAdminOperationException"/> class.
    /// </summary>
    public HonuaAdminOperationException()
        : this("Honua Admin operation failed.", operation: null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaAdminOperationException"/> class.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    public HonuaAdminOperationException(string message)
        : this(message, operation: null)
    {
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaAdminOperationException"/> class with an inner exception.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    /// <param name="innerException">The inner exception that caused this exception.</param>
    public HonuaAdminOperationException(string message, Exception innerException)
        : this(message, operation: null, innerException: innerException)
    {
    }

    /// <summary>
    /// The operation that failed.
    /// </summary>
    public string? Operation { get; }

    /// <summary>Normalized failure receipt describing this admin operation failure.</summary>
    public override Honua.Sdk.Abstractions.HonuaFailureReceipt? FailureReceipt { get; }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaAdminOperationException"/> class.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    /// <param name="operation">The operation that failed.</param>
    public HonuaAdminOperationException(string message, string? operation = null)
        : base(message)
    {
        Operation = operation;
        FailureReceipt = BuildReceipt(operation);
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="HonuaAdminOperationException"/> class with an inner exception.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    /// <param name="operation">The operation that failed.</param>
    /// <param name="innerException">The inner exception that caused this exception.</param>
    public HonuaAdminOperationException(string message, string? operation, Exception innerException)
        : base(message, innerException)
    {
        Operation = operation;
        FailureReceipt = BuildReceipt(operation);
    }

    private static Honua.Sdk.Abstractions.HonuaFailureReceipt BuildReceipt(string? operation) =>
        new()
        {
            ProtocolCode = string.IsNullOrWhiteSpace(operation) ? null : operation.Trim(),
            Kind = Honua.Sdk.Abstractions.HonuaFailureKind.Unknown,
            Code = "admin_operation_failed",
            Retryable = false,
            ProtocolMetadata = new Honua.Sdk.Abstractions.HonuaProtocolMetadata()
        };
}
