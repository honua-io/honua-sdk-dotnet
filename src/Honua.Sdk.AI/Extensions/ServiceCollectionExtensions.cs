// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.AI.Internal;
using Honua.Sdk.AI.Safety;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.Processes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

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

        var optionsBuilder = services.AddOptions<HonuaAgentToolkitOptions>();
        if (configure is not null)
        {
            optionsBuilder.Configure(configure);
        }

        optionsBuilder
            .Validate(ValidateToolkitOptions, "Invalid HonuaAgentToolkitOptions configuration.")
            .ValidateOnStart();

        services.TryAddSingleton(sp => sp.GetRequiredService<IOptions<HonuaAgentToolkitOptions>>().Value);
        services.TryAddSingleton(sp =>
            sp.GetRequiredService<IOptions<HonuaAgentToolkitOptions>>().Value.Policy ?? new HonuaAgentSafetyPolicy());
        services.TryAddSingleton<HonuaAgentClientOriginResolver>();
        services.AddTransient(sp =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaAgentToolkitOptions>>().Value;
            var clients = ResolveAgentClients(sp);
            var resolver = sp.GetRequiredService<HonuaAgentClientOriginResolver>();
            return new HonuaAgentToolkit(clients with { Origins = resolver.Resolve(sp, clients) }, options);
        });

        return services;
    }

    private static bool ValidateToolkitOptions(HonuaAgentToolkitOptions options)
        => options.TargetOrigin is null
            || (options.TargetOrigin.IsAbsoluteUri && !string.IsNullOrWhiteSpace(options.TargetOrigin.Host));

    private static HonuaAgentClients ResolveAgentClients(IServiceProvider sp) => new()
    {
        SourceFactory = ResolveLayerSourceFactory(sp),
        FeatureQueryClient = sp.GetKeyedService<IHonuaFeatureQueryClient>(FeatureProtocolIds.Grpc)
            ?? sp.GetServices<IHonuaFeatureQueryClient>()
                .LastOrDefault(static client => HonuaToolClients.CanAddressLayers(client.ProviderName)),
        FeatureDescriptorClient = sp.GetKeyedService<IHonuaFeatureDescriptorClient>(FeatureProtocolIds.Grpc)
            ?? sp.GetServices<IHonuaFeatureDescriptorClient>()
                .LastOrDefault(static client => HonuaToolClients.CanAddressLayers(client.ProviderName)),
        FeatureServerClient = sp.GetService<IHonuaFeatureServerClient>(),
        SceneClient = sp.GetService<IHonuaSceneClient>(),
        PortalClient = sp.GetService<IHonuaPortalClient>(),
        CatalogClient = sp.GetService<IHonuaCatalogClient>(),
        ProcessesClient = sp.GetService<IHonuaProcessesClient>(),
        AdminOpsClient = sp.GetService<IHonuaAdminOpsClient>(),
        AdminObservabilityClient = sp.GetService<IHonuaAdminObservabilityClient>(),
    };

    // AddHonua registers a source factory even when no enabled module can open a layer.
    private static IHonuaSourceFactory? ResolveLayerSourceFactory(IServiceProvider sp)
    {
        var factory = sp.GetService<IHonuaSourceFactory>();
        try
        {
            _ = factory?.Layer("any", 0);
        }
        catch (HonuaConfigurationException)
        {
            return null;
        }
        catch (Exception refusal) when (refusal is not OperationCanceledException)
        {
            return factory;
        }

        return factory;
    }
}
