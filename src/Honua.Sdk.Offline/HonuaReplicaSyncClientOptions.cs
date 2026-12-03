// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;

namespace Honua.Sdk.Offline;

/// <summary>Configuration options for <see cref="ReplicaSyncClient"/>.</summary>
public sealed class HonuaReplicaSyncClientOptions : HonuaAuthenticatedClientOptionsBase
{
    /// <summary>Maximum response body size buffered per replica sync call (defaults to 64 MiB).</summary>
    public long MaxResponseBytes { get; set; } = ReplicaSyncClient.DefaultMaxResponseBytes;

    internal static void Validate(HonuaReplicaSyncClientOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        HonuaClientOptionsValidation.ValidateBaseAddress(options.BaseAddress, "Honua Replica Sync");
        HonuaClientOptionsValidation.ValidateTimeout(options.Timeout, "Honua Replica Sync");
        if (options.MaxResponseBytes <= 0)
        {
            throw new HonuaConfigurationException($"{nameof(MaxResponseBytes)} must be greater than zero.");
        }
    }

    internal static void ValidateBaseAddress(Uri? baseAddress)
        => HonuaClientOptionsValidation.ValidateBaseAddress(baseAddress, "Honua Replica Sync");
}
