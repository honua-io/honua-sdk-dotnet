// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

namespace Honua.Sdk.Abstractions;

/// <summary>
/// Base type for every exception thrown by an official <c>Honua.Sdk.*</c> client.
/// Callers can write a single <c>catch (HonuaException)</c> to handle any SDK
/// failure uniformly without having to enumerate per-protocol exception types
/// (<c>HonuaGrpcException</c>, <c>HonuaAdminApiException</c>,
/// <c>HonuaStacException</c>, etc., all derive from this class).
/// </summary>
public abstract class HonuaException : Exception
{
    /// <summary>
    /// The HTTP status code associated with the failure, normalized to an <see cref="int"/>, or
    /// <see langword="null"/> for non-HTTP transports (e.g. gRPC) or failures with no status.
    /// Lets callers branch on status uniformly without downcasting to a per-protocol exception type.
    /// </summary>
    public virtual int? HttpStatus => null;

    /// <summary>The RFC 7807 problem document the server returned, or null; protocol-specific detail lives on derived types.</summary>
    public virtual HonuaProblemDetails? ProblemDetails => null;

    /// <summary>The normalized machine terminal receipt, when the failure came from a remote protocol.</summary>
    public virtual HonuaFailureReceipt? FailureReceipt => null;

    /// <summary>Normalized machine failure kind available without protocol-specific downcasting.</summary>
    public HonuaFailureKind FailureKind => FailureReceipt?.Kind ?? HonuaFailureKind.Unknown;

    /// <summary>Stable server machine code, when known.</summary>
    public string? MachineCode => FailureReceipt?.Code;

    /// <summary>Whether the server or protocol declares the terminal failure retryable.</summary>
    public bool Retryable => FailureReceipt?.Retryable ?? false;

    /// <summary>Known retry delay.</summary>
    public TimeSpan? RetryAfter => FailureReceipt?.RetryAfter;

    /// <summary>Server correlation/request identity.</summary>
    public string? CorrelationId => FailureReceipt?.CorrelationId;

    /// <summary>Field- or item-addressable validation failures.</summary>
    public IReadOnlyList<HonuaFieldFailure> FieldErrors => FailureReceipt?.FieldErrors ?? [];

    /// <summary>Safe protocol response headers and trailers.</summary>
    public HonuaProtocolMetadata ProtocolMetadata => FailureReceipt?.ProtocolMetadata ?? HonuaProtocolMetadata.Empty;

    /// <summary>Whether the failure represents rate limiting or capacity throttling.</summary>
    public bool IsThrottled => FailureKind == HonuaFailureKind.Throttled || HttpStatus == 429;

    /// <summary>Whether the failure represents an authentication or authorization rejection.</summary>
    public bool IsAuthFailure =>
        FailureKind is HonuaFailureKind.Authentication or HonuaFailureKind.Authorization ||
        HttpStatus is 401 or 403 or 498 or 499;

    /// <summary>
    /// Creates a new <see cref="HonuaException"/> with no message.
    /// </summary>
    protected HonuaException()
    {
    }

    /// <summary>
    /// Creates a new <see cref="HonuaException"/> with the specified message.
    /// </summary>
    /// <param name="message">Human-readable description of the failure.</param>
    protected HonuaException(string? message) : base(message)
    {
    }

    /// <summary>
    /// Creates a new <see cref="HonuaException"/> with the specified message and inner exception.
    /// </summary>
    /// <param name="message">Human-readable description of the failure.</param>
    /// <param name="innerException">The underlying transport, parsing, or domain error.</param>
    protected HonuaException(string? message, Exception? innerException) : base(message, innerException)
    {
    }
}
