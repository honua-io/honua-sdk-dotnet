// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Internal.Http;
using Honua.Sdk.OgcFeatures.Internal;
using Honua.Sdk.OgcFeatures.OData;
using Honua.Sdk.OgcFeatures.OData.Extensions;
using Microsoft.Extensions.Configuration;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for the Honua OData v4 client.</summary>
public static class HonuaODataServiceCollectionExtensions
{
    /// <summary>Registers the Honua OData v4 client targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaOData(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaODataClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaOData(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers the Honua OData v4 client configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaOData(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaODataClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaOData(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            BindODataOptions(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    private static void BindODataOptions(IConfigurationSection section, HonuaODataClientOptions options)
    {
        if (OgcRestRegistrationHelper.ReadNonEmptyString(section, nameof(HonuaODataClientOptions.BasePath)) is { } basePath)
        {
            options.BasePath = basePath;
        }

        if (OgcRestRegistrationHelper.ReadInt64(section, nameof(HonuaODataClientOptions.MaxResponseBytes)) is { } maxBytes)
        {
            options.MaxResponseBytes = maxBytes;
        }

        if (OgcRestRegistrationHelper.ReadInt32(section, nameof(HonuaODataClientOptions.MaxAutoPages)) is { } maxPages)
        {
            options.MaxAutoPages = maxPages;
        }
    }
}
