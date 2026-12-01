// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using System.Diagnostics.CodeAnalysis;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.ConsoleShare.Extensions;

/// <summary>Extension methods for registering Console Share clients.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers the Honua Console Share access, public-link, and embed-token client.</summary>
    public static IServiceCollection AddHonuaConsoleShare(
        this IServiceCollection services,
        Action<HonuaConsoleShareClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        AddConsoleShareClient<IHonuaConsoleShareClient, HonuaConsoleShareClient>(services, configure);
        return services;
    }

    /// <summary>Registers the Honua Console Share export-definition, export-run, and Share-traffic admin client.</summary>
    public static IServiceCollection AddHonuaConsoleShareExport(
        this IServiceCollection services,
        Action<HonuaConsoleShareClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        AddConsoleShareClient<IHonuaConsoleShareExportClient, HonuaConsoleShareExportClient>(services, configure);
        return services;
    }

    /// <summary>Registers the Honua Console Share open-data / DCAT / STAC publication client.</summary>
    public static IServiceCollection AddHonuaConsoleShareOpenData(
        this IServiceCollection services,
        Action<HonuaConsoleShareClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        AddConsoleShareClient<IHonuaConsoleShareOpenDataClient, HonuaConsoleShareOpenDataClient>(services, configure);
        return services;
    }

    private static void AddConsoleShareClient<
        TClient,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TImplementation>(
        IServiceCollection services,
        Action<HonuaConsoleShareClientOptions> configure)
        where TClient : class
        where TImplementation : class, TClient
    {
        var name = typeof(TClient).Name;
        var snapshot = HonuaOptionsRegistration.CaptureAndRegisterNamed(
            services,
            name,
            new HonuaNamedOptionsRegistration<HonuaConsoleShareClientOptions>(configure, ValidateOptions));

        var httpBuilder = services.AddHttpClient<TClient, TImplementation>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptionsMonitor<HonuaConsoleShareClientOptions>>().Get(name);
            client.BaseAddress = options.BaseAddress;
            client.Timeout = Honua.Sdk.Abstractions.HonuaResilienceTimeouts.HttpClientTimeout(
                options.Timeout,
                options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaConsoleShareClientOptions>(
            sp.GetRequiredService<IOptionsMonitor<HonuaConsoleShareClientOptions>>().Get(name),
            "console-share",
            HonuaConsoleShareClientOptions.ValidateBaseAddress));

        httpBuilder.ConfigureNamedHonuaRestHttpClient(
            name,
            new HonuaNamedHttpOptions<HonuaConsoleShareClientOptions>(snapshot));
    }

    private static void ValidateOptions(HonuaConsoleShareClientOptions options)
    {
        HonuaConsoleShareClientOptions.ValidateBaseAddress(options.BaseAddress);
        HonuaConsoleShareClientOptions.ValidateTimeout(options.Timeout);
    }
}
