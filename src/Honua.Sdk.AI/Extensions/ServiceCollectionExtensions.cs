// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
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
        services.TryAddSingleton<HonuaTargetOriginResolver>();
        services.AddTransient(sp =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaAgentToolkitOptions>>().Value;
            var clients = ResolveAgentClients(sp);
            var resolver = sp.GetRequiredService<HonuaTargetOriginResolver>();
            clients = clients with { TargetOrigin = options.TargetOrigin ?? resolver.InferTargetOrigin(sp, clients) };
            return new HonuaAgentToolkit(clients, options);
        });

        return services;
    }

    private static bool ValidateToolkitOptions(HonuaAgentToolkitOptions options)
        => options.TargetOrigin is null
            || (options.TargetOrigin.IsAbsoluteUri && !string.IsNullOrWhiteSpace(options.TargetOrigin.Host));

    private static HonuaAgentClients ResolveAgentClients(IServiceProvider sp) => new()
    {
        SourceFactory = sp.GetService<IHonuaSourceFactory>(),
        FeatureQueryClient = sp.GetKeyedService<IHonuaFeatureQueryClient>(FeatureProtocolIds.Grpc)
            ?? sp.GetService<IHonuaFeatureQueryClient>(),
        FeatureDescriptorClient = sp.GetKeyedService<IHonuaFeatureDescriptorClient>(FeatureProtocolIds.Grpc)
            ?? sp.GetService<IHonuaFeatureDescriptorClient>(),
        FeatureServerClient = sp.GetService<IHonuaFeatureServerClient>(),
        SceneClient = sp.GetService<IHonuaSceneClient>(),
        PortalClient = sp.GetService<IHonuaPortalClient>(),
        CatalogClient = sp.GetService<IHonuaCatalogClient>(),
        ProcessesClient = sp.GetService<IHonuaProcessesClient>(),
        AdminOpsClient = sp.GetService<IHonuaAdminOpsClient>(),
        AdminObservabilityClient = sp.GetService<IHonuaAdminObservabilityClient>(),
    };

    private sealed class HonuaTargetOriginResolver
    {
        private readonly ConcurrentDictionary<string, Uri?> _legacyHttpClientOriginCache = new(StringComparer.Ordinal);

        public Uri? InferTargetOrigin(IServiceProvider sp, HonuaAgentClients clients)
        {
            var lookup = new OriginLookup(sp, BuildOriginMap(sp));
            ReadOnlySpan<Uri?> candidates =
            [
                clients.SourceFactory is not null || clients.FeatureQueryClient is not null ? ResolveOrigin(lookup, new(nameof(IHonuaFeatureQueryClient), null)) : null,
                clients.FeatureServerClient is not null ? ResolveOrigin(lookup, new(nameof(IHonuaFeatureServerClient), FeatureServerHttpClientName)) : null,
                clients.SceneClient is not null ? ResolveOrigin(lookup, new(nameof(IHonuaSceneClient), SceneHttpClientName)) : null,
                clients.PortalClient is not null ? ResolveOrigin(lookup, new(nameof(IHonuaPortalClient), PortalHttpClientName)) : null,
                clients.CatalogClient is not null ? ResolveOrigin(lookup, new(nameof(IHonuaCatalogClient), null)) : null,
                clients.ProcessesClient is not null ? ResolveOrigin(lookup, new(nameof(IHonuaProcessesClient), nameof(IHonuaProcessesClient))) : null,
                clients.AdminOpsClient is not null || clients.AdminObservabilityClient is not null ? ResolveOrigin(lookup, new(nameof(IHonuaAdminClient), nameof(IHonuaAdminClient))) : null,
            ];

            return SelectSingleOrigin(candidates);
        }

        private readonly record struct OriginLookup(IServiceProvider Services, Dictionary<string, Uri?> OriginsByKey);

        private readonly record struct OriginKey(string ClientKey, string? LegacyHttpClientName);

        private static Dictionary<string, Uri?> BuildOriginMap(IServiceProvider sp)
        {
            var map = new Dictionary<string, Uri?>(StringComparer.Ordinal);
            foreach (var entry in sp.GetServices<HonuaClientOrigin>())
            {
                map[entry.ClientKey] = entry.ResolveBaseAddress(sp);
            }

            return map;
        }

        private Uri? ResolveOrigin(OriginLookup lookup, OriginKey key)
        {
            if (lookup.OriginsByKey.TryGetValue(key.ClientKey, out var registered) && registered is not null)
            {
                return registered;
            }

            return key.LegacyHttpClientName is not null
                ? _legacyHttpClientOriginCache.GetOrAdd(
                    key.LegacyHttpClientName,
                    name => ProbeLegacyNamedHttpClient(lookup.Services, name))
                : null;
        }

        private static Uri? ProbeLegacyNamedHttpClient(IServiceProvider sp, string clientName)
        {
            var monitor = sp.GetService<IOptionsMonitor<HttpClientFactoryOptions>>();
            if (monitor is null || monitor.Get(clientName).HttpClientActions.Count == 0)
            {
                return null;
            }

            var httpClientFactory = sp.GetService<IHttpClientFactory>();
            if (httpClientFactory is null)
            {
                return null;
            }

            using var client = httpClientFactory.CreateClient(clientName);
            return client.BaseAddress;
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
    }
}
