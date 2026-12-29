// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.Grpc;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Wfs;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk;

internal sealed class HonuaSourceFactory(IServiceProvider serviceProvider) : IHonuaSourceFactory
{
    private static readonly Dictionary<string, (string ClientKey, string Path)> Endpoints = new(StringComparer.Ordinal)
    {
        [FeatureProtocolIds.Grpc] = (nameof(IHonuaGrpcClient), string.Empty),
        [FeatureProtocolIds.GeoServicesFeatureService] = (nameof(IHonuaFeatureServerClient), "rest/services/"),
        [FeatureProtocolIds.OgcFeatures] = (nameof(IHonuaOgcFeaturesClient), "ogc/features/"),
        [FeatureProtocolIds.Wfs] = (nameof(IHonuaWfsClient), "wfs"),
    };

    private readonly IServiceProvider _serviceProvider =
        serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));

    public IHonuaSource Layer(string serviceId, int layerId, string? protocol = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceId);
        ArgumentOutOfRangeException.ThrowIfNegative(layerId);

        var (resolvedProtocol, resolvedClient) = ResolveLayerProtocolAndClient(protocol);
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

        return CreateSource(descriptor, resolvedClient);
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
        EnsureServedByConfiguredAddress(descriptor);
        return CreateSource(descriptor, preResolvedQueryClient: null);
    }

    private void EnsureServedByConfiguredAddress(SourceDescriptor descriptor)
    {
        if (!Endpoints.TryGetValue(descriptor.CanonicalProtocol, out var endpoint)
            || ConfiguredAddress(endpoint.ClientKey) is not { } configuredAddress
            || IsPathOrMissing(descriptor.Locator.Url))
        {
            return;
        }

        var root = configuredAddress.GetLeftPart(UriPartial.Path).TrimEnd('/');
        if (AbsoluteUrl(descriptor.Locator.Url, configuredAddress.Scheme) is not { } sourceUrl)
        {
            throw new HonuaConfigurationException(
                $"The address of source '{descriptor.Id}' does not say which server it is on. " +
                $"Write a complete http or https URL below '{root}', or a path that starts with one slash.");
        }

        if (!IsServedBy($"{root}/{endpoint.Path}", sourceUrl))
        {
            throw new HonuaConfigurationException(
                $"Source '{descriptor.Id}' is at '{sourceUrl.GetLeftPart(UriPartial.Path)}', but the {descriptor.CanonicalProtocol} client " +
                $"is configured for '{root}'. Configure a client with the base address of that server to open the source.");
        }
    }

    private static bool IsPathOrMissing(string? url)
        => url.AsSpan().Trim() is [] or ['/'] or ['/', not ('/' or '\\'), ..];

    private static Uri? AbsoluteUrl(string? url, string defaultScheme)
    {
        var trimmed = url?.Trim();
        var withScheme = trimmed?.StartsWith("//", StringComparison.Ordinal) is true ? $"{defaultScheme}:{trimmed}" : trimmed;
        return Uri.TryCreate(withScheme, UriKind.Absolute, out var absolute)
            && (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps)
                ? absolute
                : null;
    }

    // An endpoint without a trailing slash is one address; the others hold their sources below them.
    private static bool IsServedBy(string endpointUrl, Uri sourceUrl)
    {
        var sourcePath = sourceUrl.GetLeftPart(UriPartial.Path).TrimEnd('/');
        return endpointUrl[^1] == '/'
            ? $"{sourcePath}/".StartsWith(endpointUrl, StringComparison.OrdinalIgnoreCase)
            : sourcePath.Equals(endpointUrl, StringComparison.OrdinalIgnoreCase);
    }

    private Uri? ConfiguredAddress(string clientKey)
        => _serviceProvider.GetServices<HonuaClientOrigin>()
            .LastOrDefault(origin => origin.ClientKey == clientKey)?
            .ResolveBaseAddress(_serviceProvider);

    private HonuaSource CreateSource(SourceDescriptor descriptor, IHonuaFeatureQueryClient? preResolvedQueryClient)
    {
        var canonical = descriptor.CanonicalProtocol;
        var queryClient = preResolvedQueryClient
            ?? ResolveQueryClient(canonical)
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

    private (string Protocol, IHonuaFeatureQueryClient? QueryClient) ResolveLayerProtocolAndClient(string? protocol)
    {
        if (!string.IsNullOrWhiteSpace(protocol))
        {
            return (FeatureProtocolIds.Normalize(protocol), null);
        }

        if (ResolveQueryClient(FeatureProtocolIds.Grpc) is { } grpcClient)
        {
            return (FeatureProtocolIds.Grpc, grpcClient);
        }

        if (ResolveQueryClient(FeatureProtocolIds.GeoServicesFeatureService) is { } geoServicesClient)
        {
            return (FeatureProtocolIds.GeoServicesFeatureService, geoServicesClient);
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
        if (queryClient is IHonuaFeatureEditClient direct)
        {
            return direct;
        }

        if (_serviceProvider is IKeyedServiceProvider keyed)
        {
            var resolved = keyed.GetKeyedService<IHonuaFeatureEditClient>(canonicalProtocol);
            if (resolved is not null)
            {
                return resolved;
            }
        }

        return _serviceProvider
            .GetServices<IHonuaFeatureEditClient>()
            .FirstOrDefault(client => FeatureProtocolIds.Matches(client.ProviderName, canonicalProtocol));
    }

    private IHonuaFeatureDescriptorClient? ResolveDescriptorClient(string canonicalProtocol, IHonuaFeatureQueryClient queryClient)
    {
        if (queryClient is IHonuaFeatureDescriptorClient direct)
        {
            return direct;
        }

        if (_serviceProvider is IKeyedServiceProvider keyed)
        {
            var resolved = keyed.GetKeyedService<IHonuaFeatureDescriptorClient>(canonicalProtocol);
            if (resolved is not null)
            {
                return resolved;
            }
        }

        return _serviceProvider
            .GetServices<IHonuaFeatureDescriptorClient>()
            .FirstOrDefault(client => FeatureProtocolIds.Matches(client.ProviderName, canonicalProtocol));
    }
}
