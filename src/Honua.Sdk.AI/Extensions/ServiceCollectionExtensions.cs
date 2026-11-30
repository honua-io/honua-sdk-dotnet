// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Admin;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.Processes;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk.AI.Extensions;

/// <summary>Dependency injection registration extensions for <see cref="HonuaAgentToolkit"/>.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers <see cref="HonuaAgentToolkit"/> and its safety policy with the DI container.</summary>
    public static IServiceCollection AddHonuaAI(
        this IServiceCollection services,
        Action<HonuaAgentToolkitOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new HonuaAgentToolkitOptions();
        configure?.Invoke(options);

        services.AddSingleton(options);
        services.AddSingleton(options.Policy);
        services.AddTransient(sp =>
        {
            var clients = new HonuaAgentClients
            {
                TargetOrigin = options.TargetOrigin,
                FeatureServerClient = sp.GetService<IHonuaFeatureServerClient>(),
                SceneClient = sp.GetService<IHonuaSceneClient>(),
                PortalClient = sp.GetService<IHonuaPortalClient>(),
                ProcessesClient = sp.GetService<IHonuaProcessesClient>(),
                AdminOpsClient = sp.GetService<IHonuaAdminOpsClient>(),
                AdminObservabilityClient = sp.GetService<IHonuaAdminObservabilityClient>(),
            };
            return new HonuaAgentToolkit(clients, options);
        });

        return services;
    }
}
