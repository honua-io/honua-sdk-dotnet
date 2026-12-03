// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.AI;
using Honua.Sdk.AI.Extensions;
using Honua.Sdk.AI.Mcp;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for <see cref="HonuaAgentToolkit"/> and <see cref="IHonuaMcpClient"/>.</summary>
public static class HonuaAIServiceCollectionExtensions
{
    /// <summary>Registers <see cref="HonuaAgentToolkit"/> pinned to <paramref name="targetOrigin"/> with optional configuration overrides.</summary>
    public static IServiceCollection AddHonuaAI(
        this IServiceCollection services,
        Uri targetOrigin,
        Action<HonuaAgentToolkitOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(targetOrigin);
        return services.AddHonuaAI(options =>
        {
            options.TargetOrigin = targetOrigin;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua MCP client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaMcpClient(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaMcpClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaMcpClient(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua MCP client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaMcpClient(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaMcpClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaMcpClient(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            BindMcpOptions(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    private static void BindMcpOptions(IConfigurationSection section, HonuaMcpClientOptions options)
    {
        HonuaOptionsRegistration.TryReadString(section, nameof(HonuaMcpClientOptions.EndpointPath), value => options.EndpointPath = value);
        HonuaOptionsRegistration.TryReadString(section, nameof(HonuaMcpClientOptions.ProtocolVersion), value => options.ProtocolVersion = value);
        HonuaOptionsRegistration.TryReadString(section, nameof(HonuaMcpClientOptions.ClientName), value => options.ClientName = value);
        HonuaOptionsRegistration.TryReadString(section, nameof(HonuaMcpClientOptions.ClientVersion), value => options.ClientVersion = value);
        HonuaOptionsRegistration.TryReadLong(section, nameof(HonuaMcpClientOptions.MaxResponseBytes), value => options.MaxResponseBytes = value);
    }
}
