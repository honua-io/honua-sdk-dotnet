// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Processes.Extensions;

/// <summary>
/// Extension methods for registering OGC API Processes clients.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Honua OGC API Processes client.
    /// </summary>
    public static IServiceCollection AddHonuaProcesses(
        this IServiceCollection services,
        Action<HonuaProcessesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(services, configure, static o => { HonuaProcessesClientOptions.ValidateBaseAddress(o.BaseAddress);
        HonuaProcessesClientOptions.ValidateTimeout(o.Timeout); });
        HonuaOptionsRegistration.RegisterOrigin<HonuaProcessesClientOptions>(services, nameof(IHonuaProcessesClient));
        var httpBuilder = services.AddHttpClient<IHonuaProcessesClient, HonuaProcessesClient>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaProcessesClientOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = Honua.Sdk.Abstractions.HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaProcessesClientOptions>(sp.GetRequiredService<IOptions<HonuaProcessesClientOptions>>().Value, "processes", HonuaProcessesClientOptions.ValidateBaseAddress));

        httpBuilder.ConfigureHonuaRestHttpClient<HonuaProcessesClientOptions>(snapshot);

        return services;
    }
}
