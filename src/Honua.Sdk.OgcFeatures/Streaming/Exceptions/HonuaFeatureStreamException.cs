// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Net.WebSockets;
using Honua.Sdk.Abstractions;

namespace Honua.Sdk.OgcFeatures.Streaming.Exceptions;

/// <summary>Exception thrown when a Honua real-time feature stream operation fails.</summary>
public sealed class HonuaFeatureStreamException : HonuaException
{
    private readonly HonuaFailureReceipt _failureReceipt;

    /// <summary>Initializes a new instance of the <see cref="HonuaFeatureStreamException"/> class.</summary>
    public HonuaFeatureStreamException()
        : this("Honua feature stream operation failed.", "stream-error", null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaFeatureStreamException"/> class with a message.</summary>
    public HonuaFeatureStreamException(string message)
        : this(message, "stream-error", null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaFeatureStreamException"/> class with a message and inner exception.</summary>
    public HonuaFeatureStreamException(string message, Exception innerException)
        : this(message, "stream-error", innerException)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="HonuaFeatureStreamException"/> class with a stream error code.</summary>
    public HonuaFeatureStreamException(string message, string? errorCode, Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorCode = errorCode;
        _failureReceipt = BuildReceipt(errorCode);
    }

    /// <summary>Machine-readable server or transport error code, when available.</summary>
    public string? ErrorCode { get; }

    /// <summary>Subscription identifier associated with the failure, when available.</summary>
    public string? SubscriptionId { get; init; }

    /// <summary>WebSocket close status observed when the stream closed, when available.</summary>
    public WebSocketCloseStatus? CloseStatus { get; init; }

    /// <summary>WebSocket close status description observed when the stream closed, when available.</summary>
    public string? CloseStatusDescription { get; init; }

    /// <summary>Normalized machine failure receipt for the stream failure.</summary>
    public override HonuaFailureReceipt? FailureReceipt => _failureReceipt;

    private static HonuaFailureReceipt BuildReceipt(string? errorCode)
    {
        var resolvedCode = string.IsNullOrWhiteSpace(errorCode) ? "stream-error" : errorCode;
        var kind = resolvedCode switch
        {
            "message-too-large" or "invalid-subscription" or "invalid-cursor" or "invalid-unsubscribe"
                or "invalid-subscription-id" or "invalid-subscription-mode" or "unsupported-filter-language" => HonuaFailureKind.Validation,
            "subscription-not-found" => HonuaFailureKind.NotFound,
            "subscription-limit-reached" => HonuaFailureKind.Throttled,
            "connect-timeout" => HonuaFailureKind.Timeout,
            "connect-failed" => HonuaFailureKind.Transport,
            "unauthorized" => HonuaFailureKind.Authentication,
            _ => HonuaFailureKind.Unavailable,
        };

        return new HonuaFailureReceipt
        {
            Kind = kind,
            ProtocolCode = resolvedCode,
            Code = resolvedCode,
            Retryable = kind is HonuaFailureKind.Unavailable or HonuaFailureKind.Timeout or HonuaFailureKind.Transport,
        };
    }
}
