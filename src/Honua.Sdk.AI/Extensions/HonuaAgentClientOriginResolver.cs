// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Collections.Concurrent;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.AI.Internal;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.Processes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.AI.Extensions;

internal sealed class HonuaAgentClientOriginResolver
{
    private static readonly OriginKey FeatureServerKey = new(nameof(IHonuaFeatureServerClient), "Honua.Sdk.GeoServices.FeatureServer");

    private static readonly Dictionary<string, OriginKey> KeysByProtocol = new(StringComparer.Ordinal)
    {
        [FeatureProtocolIds.Grpc] = new("IHonuaGrpcClient"),
        [FeatureProtocolIds.GeoServicesFeatureService] = FeatureServerKey,
        [FeatureProtocolIds.OgcFeatures] = new("IHonuaOgcFeaturesClient"),
        [FeatureProtocolIds.Wfs] = new("IHonuaWfsClient"),
    };

    private readonly ConcurrentDictionary<string, Uri?> _namedHttpClientOrigins = new(StringComparer.Ordinal);

    public HonuaAgentClientOrigins Resolve(IServiceProvider services, HonuaAgentClients clients)
    {
        var lookup = new OriginLookup(services, RegisteredOrigins(services));
        return new HonuaAgentClientOrigins
        {
            SourceFactory = ResolveProtocol(lookup, DefaultLayerProtocol(services)),
            FeatureQuery = ResolveProtocol(lookup, clients.FeatureQueryClient?.ProviderName),
            FeatureDescriptor = ResolveProtocol(lookup, clients.FeatureDescriptorClient?.ProviderName),
            FeatureServer = ResolveOrigin(lookup, FeatureServerKey),
            Scenes = ResolveOrigin(lookup, new(nameof(IHonuaSceneClient), "HonuaSceneClient")),
            Portal = ResolveOrigin(lookup, new(nameof(IHonuaPortalClient), "Honua.Sdk.GeoServices.Portal")),
            Catalog = ResolveOrigin(lookup, new(nameof(IHonuaCatalogClient))),
            Processes = ResolveOrigin(lookup, new(nameof(IHonuaProcessesClient), nameof(IHonuaProcessesClient))),
            Admin = ResolveOrigin(lookup, new(nameof(IHonuaAdminClient), nameof(IHonuaAdminClient))),
        };
    }

    private static string DefaultLayerProtocol(IServiceProvider services)
        => services.GetKeyedService<IHonuaFeatureQueryClient>(FeatureProtocolIds.Grpc) is not null
            || services.GetServices<IHonuaFeatureQueryClient>()
                .Any(client => FeatureProtocolIds.Matches(client.ProviderName, FeatureProtocolIds.Grpc))
            ? FeatureProtocolIds.Grpc
            : FeatureProtocolIds.GeoServicesFeatureService;

    private static Dictionary<string, Uri?> RegisteredOrigins(IServiceProvider services)
    {
        var origins = new Dictionary<string, Uri?>(StringComparer.Ordinal);
        foreach (var registration in services.GetServices<HonuaClientOrigin>())
        {
            origins[registration.ClientKey] = registration.ResolveBaseAddress(services);
        }

        return origins;
    }

    private Uri? ResolveProtocol(OriginLookup lookup, string? protocol)
        => !string.IsNullOrWhiteSpace(protocol) && KeysByProtocol.TryGetValue(FeatureProtocolIds.Normalize(protocol), out var key)
            ? ResolveOrigin(lookup, key)
            : null;

    private Uri? ResolveOrigin(OriginLookup lookup, OriginKey key)
    {
        if (lookup.OriginsByClient.TryGetValue(key.ClientKey, out var registered) && registered is not null)
        {
            return registered;
        }

        return key.HttpClientName is null
            ? null
            : _namedHttpClientOrigins.GetOrAdd(key.HttpClientName, name => ReadNamedHttpClientOrigin(lookup.Services, name));
    }

    private static Uri? ReadNamedHttpClientOrigin(IServiceProvider services, string httpClientName)
    {
        var options = services.GetService<IOptionsMonitor<HttpClientFactoryOptions>>();
        if (options is null || options.Get(httpClientName).HttpClientActions.Count == 0)
        {
            return null;
        }

        using var client = services.GetService<IHttpClientFactory>()?.CreateClient(httpClientName);
        return client?.BaseAddress;
    }

    private readonly record struct OriginLookup(IServiceProvider Services, Dictionary<string, Uri?> OriginsByClient);

    private readonly record struct OriginKey(string ClientKey, string? HttpClientName = null);
}
