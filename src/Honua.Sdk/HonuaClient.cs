// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Cog;
using Honua.Sdk.GeoServices.Printing;
using Honua.Sdk.GeoServices.StaticMap;
using Honua.Sdk.Grpc;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Temporal;
using Honua.Sdk.Processes;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk;

/// <summary>Standalone disposable Honua client providing native-first access without requiring a DI host.</summary>
public sealed class HonuaClient : IHonuaClient, IDisposable, IAsyncDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly DiHonuaClient _inner;
    private int _disposed;

    private HonuaClient(ServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
        _inner = new DiHonuaClient(serviceProvider);
    }

    /// <summary>Creates a standalone <see cref="HonuaClient"/> targeting <paramref name="baseAddress"/> with optional configuration overrides.</summary>
    public static HonuaClient Create(Uri baseAddress, Action<HonuaSdkOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return Create(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Creates a standalone <see cref="HonuaClient"/> targeting the absolute URI string <paramref name="baseAddress"/>.</summary>
    public static HonuaClient Create(string baseAddress, Action<HonuaSdkOptions>? configure = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseAddress);
        if (!Uri.TryCreate(baseAddress, UriKind.Absolute, out var uri))
        {
            throw new HonuaConfigurationException($"Honua base address '{baseAddress}' must be an absolute URI.");
        }

        return Create(uri, configure);
    }

    /// <summary>Creates a standalone <see cref="HonuaClient"/> configured via <paramref name="configure"/>.</summary>
    public static HonuaClient Create(Action<HonuaSdkOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var services = new ServiceCollection();
        services.AddHonua(configure);
        return new HonuaClient(services.BuildServiceProvider());
    }

    /// <summary>Gets the protocol-agnostic feature source factory.</summary>
    public IHonuaSourceFactory Sources => GetInner().Sources;

    /// <summary>Gets the native gRPC client.</summary>
    public IHonuaGrpcClient Grpc => GetInner().Grpc;

    /// <summary>Gets the administrative control-plane client.</summary>
    public IHonuaAdminClient Admin => GetInner().Admin;

    /// <summary>Gets the unified catalog client.</summary>
    public IHonuaCatalogClient Catalog => GetInner().Catalog;

    /// <summary>Gets the OGC API - Processes client.</summary>
    public IHonuaProcessesClient Processes => GetInner().Processes;

    /// <summary>Gets the Cloud-Optimized GeoTIFF client.</summary>
    public IHonuaCogClient Cog => GetInner().Cog;

    /// <summary>Gets the OGC API - Features client.</summary>
    public IHonuaOgcFeaturesClient OgcFeatures => GetInner().OgcFeatures;

    /// <summary>Gets the real-time WebSocket feature stream client.</summary>
    public IHonuaFeatureStreamClient FeatureStream => GetInner().FeatureStream;

    /// <summary>Gets the temporal history, diff, timeline, and rollback client.</summary>
    public IHonuaTemporalClient Temporal => GetInner().Temporal;

    /// <summary>Gets the static map image rendering client.</summary>
    public IHonuaStaticMapClient StaticMap => GetInner().StaticMap;

    /// <summary>Gets the PrintingTools PDF and image layout export client.</summary>
    public IHonuaPrintingClient Printing => GetInner().Printing;

    /// <summary>Opens a feature layer using native gRPC by default or the specified protocol.</summary>
    public IHonuaSource Layer(string serviceId, int layerId, string? protocol = null)
        => GetInner().Layer(serviceId, layerId, protocol);

    /// <summary>Opens an OGC API - Features collection source.</summary>
    public IHonuaSource Collection(string collectionId)
        => GetInner().Collection(collectionId);

    /// <summary>Opens a feature source from an explicit <see cref="SourceDescriptor"/>.</summary>
    public IHonuaSource FromDescriptor(SourceDescriptor descriptor)
        => GetInner().FromDescriptor(descriptor);

    /// <summary>Disposes the underlying HTTP handlers, gRPC channel, and owned service container.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _serviceProvider.Dispose();
        }
    }

    /// <summary>Asynchronously disposes the underlying HTTP handlers, gRPC channel, and owned service container.</summary>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            await _serviceProvider.DisposeAsync().ConfigureAwait(false);
        }
    }

    private DiHonuaClient GetInner()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        return _inner;
    }
}

internal sealed class DiHonuaClient(IServiceProvider serviceProvider) : IHonuaClient
{
    private readonly IServiceProvider _serviceProvider =
        serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
    private readonly object _featureStreamLock = new();
    private IHonuaFeatureStreamClient? _featureStream;

    public IHonuaSourceFactory Sources => ResolveRequired<IHonuaSourceFactory>("AddHonua");

    public IHonuaGrpcClient Grpc => ResolveRequired<IHonuaGrpcClient>("UseGrpc / AddHonuaGrpc");

    public IHonuaAdminClient Admin => ResolveRequired<IHonuaAdminClient>("UseAdmin / AddHonuaAdmin");

    public IHonuaCatalogClient Catalog => ResolveRequired<IHonuaCatalogClient>("UseAdmin / AddHonuaCatalog");

    public IHonuaProcessesClient Processes => ResolveRequired<IHonuaProcessesClient>("UseProcesses / AddHonuaProcesses");

    public IHonuaCogClient Cog => ResolveRequired<IHonuaCogClient>("UseCog / AddCog");

    public IHonuaOgcFeaturesClient OgcFeatures => ResolveRequired<IHonuaOgcFeaturesClient>("UseOgcFeatures / AddHonuaOgcFeatures");

    public IHonuaFeatureStreamClient FeatureStream => GetOrResolveFeatureStream();

    public IHonuaTemporalClient Temporal => ResolveRequired<IHonuaTemporalClient>("UseTemporal / AddTemporal");

    public IHonuaStaticMapClient StaticMap => ResolveRequired<IHonuaStaticMapClient>("UseStaticMap / AddStaticMap");

    public IHonuaPrintingClient Printing => ResolveRequired<IHonuaPrintingClient>("UsePrinting / AddPrinting");

    public IHonuaSource Layer(string serviceId, int layerId, string? protocol = null)
        => Sources.Layer(serviceId, layerId, protocol);

    public IHonuaSource Collection(string collectionId)
        => Sources.Collection(collectionId);

    public IHonuaSource FromDescriptor(SourceDescriptor descriptor)
        => Sources.FromDescriptor(descriptor);

    private IHonuaFeatureStreamClient GetOrResolveFeatureStream()
    {
        if (_featureStream is { } cached)
        {
            return cached;
        }

        lock (_featureStreamLock)
        {
            return _featureStream ??= ResolveRequired<IHonuaFeatureStreamClient>("UseFeatureStream / AddFeatureStream");
        }
    }

    private TClient ResolveRequired<TClient>(string registrationHint)
        where TClient : class
        => _serviceProvider.GetService<TClient>()
            ?? throw new HonuaConfigurationException(
                $"{typeof(TClient).Name} is not registered. Enable {registrationHint} when configuring Honua.");
}
