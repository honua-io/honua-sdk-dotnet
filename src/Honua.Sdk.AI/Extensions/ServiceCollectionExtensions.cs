// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Admin;
using Honua.Sdk.AI.Internal;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.Processes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.AI.Extensions;

/// <summary>Dependency injection registration extensions for <see cref="HonuaAgentToolkit"/>.</summary>
public static class ServiceCollectionExtensions
{
    private const string FeatureServerHttpClientName = "Honua.Sdk.GeoServices.FeatureServer";
    private const string PortalHttpClientName = "Honua.Sdk.GeoServices.Portal";
    private const string SceneHttpClientName = "HonuaSceneClient";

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
                FeatureServerClient = sp.GetService<IHonuaFeatureServerClient>(),
                SceneClient = sp.GetService<IHonuaSceneClient>(),
                PortalClient = sp.GetService<IHonuaPortalClient>(),
                ProcessesClient = sp.GetService<IHonuaProcessesClient>(),
                AdminOpsClient = sp.GetService<IHonuaAdminOpsClient>(),
                AdminObservabilityClient = sp.GetService<IHonuaAdminObservabilityClient>(),
            };
            clients = clients with { TargetOrigin = options.TargetOrigin ?? InferTargetOrigin(sp, clients) };
            return new HonuaAgentToolkit(clients, options);
        });

        return services;
    }

    private static Uri? InferTargetOrigin(IServiceProvider sp, HonuaAgentClients clients)
    {
        ReadOnlySpan<Uri?> candidates =
        [
            clients.FeatureServerClient is not null ? ResolveHttpClientBaseAddress(sp, FeatureServerHttpClientName) : null,
            clients.SceneClient is not null ? ResolveHttpClientBaseAddress(sp, SceneHttpClientName) : null,
            clients.PortalClient is not null ? ResolveHttpClientBaseAddress(sp, PortalHttpClientName) ?? sp.GetService<IOptions<HonuaPortalClientOptions>>()?.Value.BaseAddress : null,
            clients.ProcessesClient is not null ? ResolveHttpClientBaseAddress(sp, nameof(IHonuaProcessesClient)) ?? sp.GetService<IOptions<HonuaProcessesClientOptions>>()?.Value.BaseAddress : null,
            (clients.AdminOpsClient is not null || clients.AdminObservabilityClient is not null) ? ResolveHttpClientBaseAddress(sp, nameof(IHonuaAdminClient)) ?? sp.GetService<IOptions<HonuaAdminClientOptions>>()?.Value.BaseAddress : null,
        ];

        return SelectSingleOrigin(candidates);
    }

    private static Uri? SelectSingleOrigin(ReadOnlySpan<Uri?> candidates)
    {
        Uri? inferred = null;
        string? normalizedOrigin = null;

        foreach (var candidate in candidates)
        {
            if (candidate is null || !candidate.IsAbsoluteUri || string.IsNullOrWhiteSpace(candidate.Host))
            {
                continue;
            }

            var origin = HonuaOriginGuard.NormalizeOrigin(candidate);
            if (normalizedOrigin is null)
            {
                normalizedOrigin = origin;
                inferred = candidate;
            }
            else if (!string.Equals(normalizedOrigin, origin, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        return inferred;
    }

    private static Uri? ResolveHttpClientBaseAddress(IServiceProvider sp, string clientName)
    {
        var monitor = sp.GetService<IOptionsMonitor<HttpClientFactoryOptions>>();
        if (monitor is null)
        {
            return null;
        }

        var actions = monitor.Get(clientName).HttpClientActions;
        if (actions.Count == 0)
        {
            return null;
        }

        using var probe = new HttpClient();
        foreach (var action in actions)
        {
            action(probe);
        }

        return probe.BaseAddress;
    }
}
