// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Coverages.Wcs;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Coverages.Extensions;

/// <summary>Dependency injection registration extensions for Honua coverage clients.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers <see cref="IHonuaOgcCoveragesClient"/> and <see cref="IHonuaRasterDataClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaCoverages(
        this IServiceCollection services,
        Action<HonuaCoveragesClientOptions> configure)
        => AddCoverageClient<HonuaOgcCoveragesClient, IHonuaOgcCoveragesClient, HonuaCoveragesClientOptions, HonuaCoveragesAuthHandler>(
            services,
            configure,
            new CoverageRegistration<HonuaCoveragesClientOptions>(
                HonuaCoveragesClientOptions.Validate,
                HonuaRasterProviderKeys.Coverages,
                "honua.ogc.coverages"));

    /// <summary>Registers <see cref="IHonuaWcsClient"/> and <see cref="IHonuaRasterDataClient"/> with the DI container.</summary>
    public static IServiceCollection AddHonuaWcs(
        this IServiceCollection services,
        Action<HonuaWcsClientOptions> configure)
        => AddCoverageClient<HonuaWcsClient, IHonuaWcsClient, HonuaWcsClientOptions, HonuaWcsAuthHandler>(
            services,
            configure,
            new CoverageRegistration<HonuaWcsClientOptions>(
                HonuaWcsClientOptions.Validate,
                HonuaRasterProviderKeys.Wcs,
                "honua.wcs"));

    private static IServiceCollection AddCoverageClient<
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TClient,
        TInterface,
        TOptions,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TAuthHandler>(
        IServiceCollection services,
        Action<TOptions> configure,
        CoverageRegistration<TOptions> registration)
        where TClient : class, TInterface, IHonuaRasterDataClient
        where TInterface : class
        where TOptions : HonuaClientOptionsBase, new()
        where TAuthHandler : DelegatingHandler
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = new TOptions();
        configure(snapshot);
        registration.Validate(snapshot);

        services.AddSingleton<IOptions<TOptions>>(Options.Create(snapshot));
        services.AddTransient<TAuthHandler>();
        var httpBuilder = services.AddHttpClient<TClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<TOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler<TAuthHandler>();

        services.AddTransient<TInterface>(sp => sp.GetRequiredService<TClient>());
        services.AddTransient<IHonuaRasterDataClient>(sp => sp.GetRequiredService<TClient>());
        services.AddKeyedTransient<IHonuaRasterDataClient>(registration.ServiceKey, (sp, _) => sp.GetRequiredService<TClient>());
        services.AddKeyedTransient<IHonuaRasterDataClient>(registration.ProviderKey, (sp, _) => sp.GetRequiredService<TClient>());

        httpBuilder.ConfigureHonuaRestHttpClient(snapshot);

        return services;
    }

    private readonly record struct CoverageRegistration<TOptions>(
        Action<TOptions> Validate,
        string ServiceKey,
        string ProviderKey);
}
