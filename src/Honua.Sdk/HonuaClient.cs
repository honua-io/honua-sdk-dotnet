// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Routing;
using Honua.Sdk.Abstractions.Scenes;
using Honua.Sdk.Admin;
using Honua.Sdk.Admin.Catalog;
using Honua.Sdk.Admin.Geocoding;
using Honua.Sdk.Catalogs.Records;
using Honua.Sdk.Catalogs.Stac;
using Honua.Sdk.Cog;
using Honua.Sdk.Cog.PmTiles;
using Honua.Sdk.Cog.Zarr;
using Honua.Sdk.ConsoleShare;
using Honua.Sdk.Coverages;
using Honua.Sdk.Coverages.Terrain;
using Honua.Sdk.Coverages.Wcs;
using Honua.Sdk.Geofencing;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.ImageServer;
using Honua.Sdk.GeoServices.MapServer;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.GeoServices.Printing;
using Honua.Sdk.GeoServices.StaticMap;
using Honua.Sdk.GeoServices.VectorTileServer;
using Honua.Sdk.GeoServices.VersionManagement;
using Honua.Sdk.Grpc;
using Honua.Sdk.OgcFeatures;
using Honua.Sdk.OgcFeatures.Temporal;
using Honua.Sdk.OgcFeatures.Tiles;
using Honua.Sdk.OgcFeatures.Wfs;
using Honua.Sdk.OgcFeatures.Wms;
using Honua.Sdk.OgcFeatures.Wmts;
using Honua.Sdk.Processes;
using Honua.Sdk.Spec;
using Honua.Sdk.Studio;
using Microsoft.Extensions.DependencyInjection;

namespace Honua.Sdk;

/// <summary>Standalone disposable Honua client providing native-first access without requiring a DI host.</summary>
public sealed class HonuaClient : IHonuaClient, IDisposable, IAsyncDisposable
{
    private readonly ServiceProvider _serviceProvider;
    private readonly DiHonuaClient _inner;
    private int _disposed;

    private HonuaClient(ServiceProvider serviceProvider, Uri? baseAddress)
    {
        _serviceProvider = serviceProvider;
        _inner = new DiHonuaClient(serviceProvider);
        BaseAddress = baseAddress;
    }

    /// <summary>Gets the configured Honua server base address, when specified.</summary>
    public Uri? BaseAddress { get; }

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
        Uri? resolvedBaseAddress = null;
        var services = new ServiceCollection();
        services.AddHonua(options =>
        {
            options.EnableFacadeDefaults();
            configure(options);
            resolvedBaseAddress = options.BaseAddress;
        });
        return new HonuaClient(services.BuildServiceProvider(), resolvedBaseAddress);
    }

    /// <summary>Normalizes a Honua server or service URL, probes server capabilities, and returns a connected <see cref="HonuaClient"/>.</summary>
    public static async Task<HonuaClient> ConnectAsync(
        Uri address,
        Action<HonuaSdkOptions>? configure = null,
        CancellationToken cancellationToken = default)
    {
        var baseAddress = HonuaConnectHelper.NormalizeServerBaseAddress(address);
        var client = Create(baseAddress, configure);
        try
        {
            await HonuaConnectHelper.ProbeServerAsync(client, client._serviceProvider, cancellationToken).ConfigureAwait(false);
            return client;
        }
        catch
        {
            await client.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Normalizes a Honua server or service URL string, probes server capabilities, and returns a connected <see cref="HonuaClient"/>.</summary>
    public static Task<HonuaClient> ConnectAsync(
        string address,
        Action<HonuaSdkOptions>? configure = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri))
        {
            throw new HonuaConfigurationException($"Honua server address '{address}' must be an absolute URI.");
        }

        return ConnectAsync(uri, configure, cancellationToken);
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

    /// <summary>Gets the forward, reverse, suggest, and batch geocoding client.</summary>
    public IHonuaGeocodingClient Geocoding => GetInner().Geocoding;

    /// <summary>Gets the Zarr multidimensional array client.</summary>
    public IHonuaZarrClient Zarr => GetInner().Zarr;

    /// <summary>Gets the PMTiles archive tile client.</summary>
    public IHonuaPmTilesClient PmTiles => GetInner().PmTiles;

    /// <summary>Gets the quantized-mesh terrain tile client.</summary>
    public IHonuaTerrainClient Terrain => GetInner().Terrain;

    /// <summary>Gets the GeoServices MapServer client.</summary>
    public IHonuaMapServerClient MapServer => GetInner().MapServer;

    /// <summary>Gets the GeoServices VectorTileServer client.</summary>
    public IHonuaVectorTileServerClient VectorTileServer => GetInner().VectorTileServer;

    /// <summary>Gets the GeoServices VersionManagementServer branch versioning client.</summary>
    public IHonuaVersionManagementClient VersionManagement => GetInner().VersionManagement;

    /// <summary>Gets the OGC WMS 1.3 map rendering client.</summary>
    public IHonuaWmsClient Wms => GetInner().Wms;

    /// <summary>Gets the OGC WMTS 1.0 tile pyramid client.</summary>
    public IHonuaWmtsClient Wmts => GetInner().Wmts;

    /// <summary>Gets the OGC WFS 2.0 feature client.</summary>
    public IHonuaWfsClient Wfs => GetInner().Wfs;

    /// <summary>Gets the OGC API Tiles client.</summary>
    public IHonuaOgcTilesClient OgcTiles => GetInner().OgcTiles;

    /// <summary>Gets the GeoServices FeatureServer client.</summary>
    public IHonuaFeatureServerClient FeatureServer => GetInner().FeatureServer;

    /// <summary>Gets the GeoServices NAServer routing client.</summary>
    public IHonuaRoutingClient Routing => GetInner().Routing;

    /// <summary>Gets the GeoServices ImageServer raster client.</summary>
    public HonuaImageServerClient ImageServer => GetInner().ImageServer;

    /// <summary>Gets the Portal sharing REST facade client.</summary>
    public IHonuaPortalClient Portal => GetInner().Portal;

    /// <summary>Gets the OGC API Coverages client.</summary>
    public IHonuaOgcCoveragesClient Coverages => GetInner().Coverages;

    /// <summary>Gets the OGC WCS 2.0.1 coverage client.</summary>
    public IHonuaWcsClient Wcs => GetInner().Wcs;

    /// <summary>Gets the STAC catalog search client.</summary>
    public IHonuaStacClient Stac => GetInner().Stac;

    /// <summary>Gets the OGC API Records catalog client.</summary>
    public IHonuaOgcRecordsClient OgcRecords => GetInner().OgcRecords;

    /// <summary>Gets the 3D Scenes catalog and access session client.</summary>
    public IHonuaSceneClient Scenes => GetInner().Scenes;

    /// <summary>Gets the Spec workspace validation, plan, and apply client.</summary>
    public IHonuaSpecClient Spec => GetInner().Spec;

    /// <summary>Gets the Console Studio analysis reports client.</summary>
    public IHonuaStudioReportsClient Studio => GetInner().Studio;

    /// <summary>Gets the Console Share access and embed-token client.</summary>
    public IHonuaConsoleShareClient ConsoleShare => GetInner().ConsoleShare;

    /// <summary>Gets the ergonomic server-backed geofencing and local monitor synchronization facade.</summary>
    public HonuaGeofenceClient Geofencing => GetInner().Geofencing;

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
