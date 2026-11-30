// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk;

internal sealed class HonuaSourceFactory(IServiceProvider serviceProvider) : IHonuaSourceFactory
{
    private readonly IServiceProvider _serviceProvider =
        serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));

    public IHonuaSource Layer(string serviceId, int layerId, string? protocol = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceId);
        ArgumentOutOfRangeException.ThrowIfNegative(layerId);

        var resolvedProtocol = ResolveLayerProtocol(protocol);
        var descriptor = new SourceDescriptor
        {
            Id = $"{serviceId}/{layerId}",
            Protocol = resolvedProtocol,
            Locator = new SourceLocator
            {
                ServiceId = serviceId,
                LayerId = layerId,
            },
        };

        return FromDescriptor(descriptor);
    }

    public IHonuaSource Collection(string collectionId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(collectionId);

        var descriptor = new SourceDescriptor
        {
            Id = collectionId,
            Protocol = FeatureProtocolIds.OgcFeatures,
            Locator = new SourceLocator
            {
                CollectionId = collectionId,
            },
        };

        return FromDescriptor(descriptor);
    }

    public IHonuaSource FromDescriptor(SourceDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        var canonical = descriptor.CanonicalProtocol;
        var queryClient = ResolveQueryClient(canonical)
            ?? throw new HonuaConfigurationException(
                $"No IHonuaFeatureQueryClient is registered for protocol '{canonical}'. " +
                "Enable the matching module in AddHonua(...) or register the protocol package directly.");

        var editClient = ResolveEditClient(canonical, queryClient);
        var descriptorClient = ResolveDescriptorClient(canonical, queryClient);

        return new HonuaSource(
            descriptor,
            queryClient,
            editClient,
            nativeClient: queryClient,
            descriptorClient: descriptorClient);
    }

    private string ResolveLayerProtocol(string? protocol)
    {
        if (!string.IsNullOrWhiteSpace(protocol))
        {
            return FeatureProtocolIds.Normalize(protocol);
        }

        if (ResolveQueryClient(FeatureProtocolIds.Grpc) is not null)
        {
            return FeatureProtocolIds.Grpc;
        }

        if (ResolveQueryClient(FeatureProtocolIds.GeoServicesFeatureService) is not null)
        {
            return FeatureProtocolIds.GeoServicesFeatureService;
        }

        throw new HonuaConfigurationException(
            "No layer-capable IHonuaFeatureQueryClient is registered. " +
            "Enable UseGrpc or UseGeoServices in AddHonua(...) before calling IHonuaSourceFactory.Layer(...).");
    }

    private IHonuaFeatureQueryClient? ResolveQueryClient(string canonicalProtocol)
    {
        if (_serviceProvider is IKeyedServiceProvider keyed)
        {
            var resolved = keyed.GetKeyedService<IHonuaFeatureQueryClient>(canonicalProtocol);
            if (resolved is not null)
            {
                return resolved;
            }
        }

        return _serviceProvider
            .GetServices<IHonuaFeatureQueryClient>()
            .FirstOrDefault(client => FeatureProtocolIds.Matches(client.ProviderName, canonicalProtocol));
    }

    private IHonuaFeatureEditClient? ResolveEditClient(string canonicalProtocol, IHonuaFeatureQueryClient queryClient)
    {
        if (_serviceProvider is IKeyedServiceProvider keyed)
        {
            var resolved = keyed.GetKeyedService<IHonuaFeatureEditClient>(canonicalProtocol);
            if (resolved is not null)
            {
                return resolved;
            }
        }

        if (queryClient is IHonuaFeatureEditClient direct)
        {
            return direct;
        }

        return _serviceProvider
            .GetServices<IHonuaFeatureEditClient>()
            .FirstOrDefault(client => FeatureProtocolIds.Matches(client.ProviderName, canonicalProtocol));
    }

    private IHonuaFeatureDescriptorClient? ResolveDescriptorClient(string canonicalProtocol, IHonuaFeatureQueryClient queryClient)
    {
        if (_serviceProvider is IKeyedServiceProvider keyed)
        {
            var resolved = keyed.GetKeyedService<IHonuaFeatureDescriptorClient>(canonicalProtocol);
            if (resolved is not null)
            {
                return resolved;
            }
        }

        if (queryClient is IHonuaFeatureDescriptorClient direct)
        {
            return direct;
        }

        return _serviceProvider
            .GetServices<IHonuaFeatureDescriptorClient>()
            .FirstOrDefault(client => FeatureProtocolIds.Matches(client.ProviderName, canonicalProtocol));
    }
}
