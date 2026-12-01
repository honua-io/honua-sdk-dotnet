// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Studio;
using Honua.Sdk.Studio.Extensions;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for HonuaStudio clients.</summary>
public static class HonuaStudioServiceCollectionExtensions
{
    /// <summary>Registers the Honua Studio clients targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaStudio(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaStudioClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaStudio(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua Studio clients configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaStudio(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaStudioClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaStudio(options =>
        {
            BindConfiguration(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    private static void BindConfiguration(IConfigurationSection section, HonuaStudioClientOptions options)
    {
        var auth = HonuaOptionsRegistration.BindBaseOptions(section, options);
        if (auth.ApiKey is not null) { options.ApiKey = auth.ApiKey; }
        if (auth.BearerToken is not null) { options.BearerToken = auth.BearerToken; }
        if (auth.AuthenticationAudience is not null) { options.AuthenticationAudience = auth.AuthenticationAudience; }
        if (auth.AuthenticationScopes is not null) { options.AuthenticationScopes = auth.AuthenticationScopes; }
    }
}
