// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;

namespace Honua.Sdk.OgcFeatures.Streaming;

/// <summary>Configuration options for the Honua real-time feature stream WebSocket client.</summary>
public sealed class HonuaFeatureStreamClientOptions : Honua.Sdk.Abstractions.HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Default maximum size in bytes accepted for a single incoming WebSocket text message.</summary>
    public const int DefaultMaxMessageBytes = 4 * 1024 * 1024;

    /// <summary>Default receive chunk buffer size in bytes for WebSocket reads.</summary>
    public const int DefaultReceiveBufferBytes = 16 * 1024;

    /// <summary>Maximum allowed size in bytes for a single incoming WebSocket message.</summary>
    public int MaxMessageBytes { get; set; } = DefaultMaxMessageBytes;

    /// <summary>Chunk buffer size in bytes used when reading WebSocket frames.</summary>
    public int ReceiveBufferBytes { get; set; } = DefaultReceiveBufferBytes;

    /// <summary>Whether active subscriptions automatically reconnect and resume from the last cursor after transport drops.</summary>
    public bool AutoReconnect { get; set; } = true;

    /// <summary>Maximum consecutive reconnect attempts that deliver no change and no heartbeat before surfacing a stream error.</summary>
    public int MaxReconnectAttempts { get; set; } = 5;

    /// <summary>Initial delay before the first automatic reconnect attempt.</summary>
    public TimeSpan ReconnectBaseDelay { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Upper bound on exponential backoff delay between automatic reconnect attempts.</summary>
    public TimeSpan ReconnectMaxDelay { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Maximum time to wait for a server heartbeat acknowledgment.</summary>
    public TimeSpan HeartbeatTimeout { get; set; } = TimeSpan.FromSeconds(10);

    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    internal static void Validate(HonuaFeatureStreamClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        HonuaClientOptionsValidation.ValidateBaseAddress(options.BaseAddress, "Honua Feature Stream");
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua Feature Stream");
        ValidateLimits(options);
    }

    internal TimeSpan CalculateReconnectDelay(int attempt)
    {
        if (ReconnectBaseDelay <= TimeSpan.Zero || ReconnectMaxDelay <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }

        var scale = Math.Pow(2, Math.Min(attempt, 10));
        var ms = Math.Min(ReconnectBaseDelay.TotalMilliseconds * scale, ReconnectMaxDelay.TotalMilliseconds);
        return TimeSpan.FromMilliseconds(ms);
    }

    private static void ValidateLimits(HonuaFeatureStreamClientOptions options)
    {
        if (options.MaxMessageBytes <= 0)
        {
            throw new HonuaConfigurationException("Honua Feature Stream MaxMessageBytes must be greater than zero.");
        }

        if (options.ReceiveBufferBytes < 1024)
        {
            throw new HonuaConfigurationException("Honua Feature Stream ReceiveBufferBytes must be at least 1024 bytes.");
        }

        if (options.MaxReconnectAttempts < 0)
        {
            throw new HonuaConfigurationException("Honua Feature Stream MaxReconnectAttempts cannot be negative.");
        }

        if (options.ReconnectBaseDelay < TimeSpan.Zero || options.ReconnectMaxDelay < TimeSpan.Zero)
        {
            throw new HonuaConfigurationException("Honua Feature Stream reconnect delays cannot be negative.");
        }

        if (options.HeartbeatTimeout <= TimeSpan.Zero)
        {
            throw new HonuaConfigurationException("Honua Feature Stream HeartbeatTimeout must be greater than zero.");
        }
    }
}
