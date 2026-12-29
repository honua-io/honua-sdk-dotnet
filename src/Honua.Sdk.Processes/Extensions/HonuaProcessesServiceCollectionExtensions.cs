// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Processes;
using Honua.Sdk.Processes.Extensions;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for HonuaProcesses clients.</summary>
public static class HonuaProcessesServiceCollectionExtensions
{
    /// <summary>Registers the Honua OGC API Processes client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaProcesses(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaProcessesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaProcesses(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua OGC API Processes client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaProcesses(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaProcessesClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaProcesses(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            HonuaOptionsRegistration.TryReadLong(configurationSection, nameof(HonuaProcessesClientOptions.MaxRawResultBytes), value => options.MaxRawResultBytes = value);
            configure?.Invoke(options);
        });
    }
}
