// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using System.Diagnostics.CodeAnalysis;
using Honua.Sdk.Internal.Http;
using Honua.Sdk.Studio.Capabilities;
using Honua.Sdk.Studio.Content;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Studio.Extensions;

/// <summary>
/// Extension methods for registering Console Studio clients.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers the Honua Console Studio clients: the analysis-report read client, the capability-manifest client, and the Studio content lifecycle client.</summary>
    public static IServiceCollection AddHonuaStudio(
        this IServiceCollection services,
        Action<HonuaStudioClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(services, configure, static o => { HonuaStudioClientOptions.ValidateBaseAddress(o.BaseAddress);
        HonuaStudioClientOptions.ValidateTimeout(o.Timeout); });

        RegisterClient<IHonuaStudioReportsClient, HonuaStudioReportsClient>(services, snapshot);
        RegisterClient<IHonuaCapabilityManifestClient, HonuaCapabilityManifestClient>(services, snapshot);
        RegisterClient<IHonuaStudioContentClient, HonuaStudioContentClient>(services, snapshot);

        return services;
    }

    private static void RegisterClient<
        TClient,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TImplementation>(
        IServiceCollection services,
        HonuaStudioClientOptions snapshot)
        where TClient : class
        where TImplementation : class, TClient
    {
        services.AddHttpClient<TClient, TImplementation>((sp, client) =>
            {
                var options = sp.GetRequiredService<IOptions<HonuaStudioClientOptions>>().Value;
                client.BaseAddress = options.BaseAddress;
                client.Timeout = Honua.Sdk.Abstractions.HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
            })
            .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaStudioClientOptions>(sp.GetRequiredService<IOptions<HonuaStudioClientOptions>>().Value, "studio", HonuaStudioClientOptions.ValidateBaseAddress))
            .ConfigureHonuaRestHttpClient<HonuaStudioClientOptions>(snapshot);
    }
}
