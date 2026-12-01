// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Data;
using Honua.Sdk.Abstractions.Features;
using Honua.Sdk.Abstractions.Routing;
using Honua.Sdk.GeoServices.FeatureServer;
using Honua.Sdk.GeoServices.GeometryServer;
using Honua.Sdk.GeoServices.ImageServer;
using Honua.Sdk.GeoServices.Portal;
using Honua.Sdk.GeoServices.Printing;
using Honua.Sdk.GeoServices.Routing;
using Honua.Sdk.GeoServices.StaticMap;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;

namespace Honua.Sdk.GeoServices.Extensions;

/// <summary>
/// Extension methods for registering Honua GeoServices clients with dependency injection.
/// </summary>
public static class ServiceCollectionExtensions
{
    private const string FeatureServerHttpClientName = "Honua.Sdk.GeoServices.FeatureServer";
    private const string RoutingHttpClientName = "Honua.Sdk.GeoServices.Routing";
    private const string ImageServerHttpClientName = "Honua.Sdk.GeoServices.ImageServer";
    private const string GeometryServerHttpClientName = "Honua.Sdk.GeoServices.GeometryServer";
    private const string StaticMapHttpClientName = "Honua.Sdk.GeoServices.StaticMap";
    private const string PrintingHttpClientName = "Honua.Sdk.GeoServices.Printing";
    private const string PortalHttpClientName = "Honua.Sdk.GeoServices.Portal";
    internal const string PortalFeatureServerPrimaryHttpClientName = "Honua.Sdk.GeoServices.Portal.FeatureServerPrimary";

    /// <summary>
    /// Registers the Honua FeatureServer client and related services with the DI container.
    /// The supplied <paramref name="configure"/> delegate is invoked exactly once to capture
    /// options; primary HTTP handler and resilience pipeline configuration are derived from
    /// that snapshot.
    /// </summary>
    /// <param name="services">The service collection to register with.</param>
    /// <param name="configure">Configuration delegate for client options.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddHonuaFeatureServer(
        this IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = CaptureSnapshot(configure);

        TryAddGeoServicesOptions(services, snapshot);
        var httpBuilder = AddGeoServicesHttpClient(services, FeatureServerHttpClientName, snapshot);
        services.AddTransient(sp =>
            new HonuaFeatureServerClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(FeatureServerHttpClientName)));
        services.AddTransient<IHonuaFeatureServerClient>(sp => sp.GetRequiredService<HonuaFeatureServerClient>());
        services.AddTransient<IHonuaFeatureServerEditClient>(sp => sp.GetRequiredService<HonuaFeatureServerClient>());
        services.AddTransient<IHonuaFeatureQueryClient>(sp => sp.GetRequiredService<HonuaFeatureServerClient>());
        services.AddKeyedTransient<IHonuaFeatureQueryClient>(
            FeatureProtocolIds.GeoServicesFeatureService,
            (sp, _) => sp.GetRequiredService<HonuaFeatureServerClient>());
        services.AddKeyedTransient<IHonuaFeatureQueryClient>(
            FeatureProtocolIds.GeoServicesFeatureServer,
            (sp, _) => sp.GetRequiredService<HonuaFeatureServerClient>());
        services.AddTransient<IHonuaFeatureEditClient>(sp => sp.GetRequiredService<HonuaFeatureServerClient>());
        services.AddKeyedTransient<IHonuaFeatureEditClient>(
            FeatureProtocolIds.GeoServicesFeatureService,
            (sp, _) => sp.GetRequiredService<HonuaFeatureServerClient>());
        services.AddKeyedTransient<IHonuaFeatureEditClient>(
            FeatureProtocolIds.GeoServicesFeatureServer,
            (sp, _) => sp.GetRequiredService<HonuaFeatureServerClient>());
        services.AddTransient<IHonuaFeatureAttachmentClient>(sp => sp.GetRequiredService<HonuaFeatureServerClient>());

        httpBuilder.ConfigureHonuaRestHttpClient(snapshot, ConfigureGeoServicesRetry);
        return services;
    }

    /// <summary>
    /// Registers the Honua GeoServices NAServer routing client with the DI container.
    /// The supplied <paramref name="configure"/> delegate is invoked exactly once to capture
    /// options; primary HTTP handler and resilience pipeline configuration are derived from
    /// that snapshot.
    /// </summary>
    /// <param name="services">The service collection to register with.</param>
    /// <param name="configure">Configuration delegate for client options.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddHonuaRouting(
        this IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = CaptureSnapshot(configure);

        TryAddGeoServicesOptions(services, snapshot);
        var httpBuilder = AddGeoServicesHttpClient(services, RoutingHttpClientName, snapshot);
        services.AddTransient(sp =>
            new HonuaRoutingClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(RoutingHttpClientName), snapshot));
        services.AddTransient<IHonuaRoutingClient>(sp => sp.GetRequiredService<HonuaRoutingClient>());

        httpBuilder.ConfigureHonuaRestHttpClient(snapshot, ConfigureGeoServicesRetry);
        return services;
    }

    /// <summary>
    /// Registers the Honua GeoServices ImageServer client with the DI container.
    /// </summary>
    /// <param name="services">The service collection to register with.</param>
    /// <param name="configure">Configuration delegate for client options.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddHonuaImageServer(
        this IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = CaptureSnapshot(configure);

        TryAddGeoServicesOptions(services, snapshot);
        var httpBuilder = AddGeoServicesHttpClient(services, ImageServerHttpClientName, snapshot);
        services.AddTransient(sp =>
            new HonuaImageServerClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(ImageServerHttpClientName)));

        // Provider-neutral raster data client (metadata, coverage statistics, windowed
        // reads) so a raster geoprocessing tool can resolve IHonuaRasterDataClient from DI.
        services.AddTransient<HonuaImageServerRasterDataClient>();
        services.AddTransient<IHonuaRasterDataClient>(
            sp => sp.GetRequiredService<HonuaImageServerRasterDataClient>());
        services.AddKeyedTransient<IHonuaRasterDataClient>(
            HonuaRasterProviderKeys.ImageServer,
            (sp, _) => sp.GetRequiredService<HonuaImageServerRasterDataClient>());
        services.AddKeyedTransient<IHonuaRasterDataClient>(
            "honua.geoservices.imageserver",
            (sp, _) => sp.GetRequiredService<HonuaImageServerRasterDataClient>());

        httpBuilder.ConfigureHonuaRestHttpClient(snapshot, ConfigureGeoServicesRetry);
        return services;
    }

    /// <summary>
    /// Registers the Honua GeoServices GeometryServer client with the DI container.
    /// </summary>
    /// <param name="services">The service collection to register with.</param>
    /// <param name="configure">Configuration delegate for client options.</param>
    /// <returns>The service collection for chaining.</returns>
    public static IServiceCollection AddHonuaGeometryServer(
        this IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = CaptureSnapshot(configure);

        TryAddGeoServicesOptions(services, snapshot);
        var httpBuilder = AddGeoServicesHttpClient(services, GeometryServerHttpClientName, snapshot);
        services.AddTransient(sp =>
            new HonuaGeometryServerClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(GeometryServerHttpClientName),
                snapshot));

        httpBuilder.ConfigureHonuaRestHttpClient(snapshot, ConfigureGeoServicesRetry);
        return services;
    }

    /// <summary>Registers the Honua StaticMap client with the DI container.</summary>
    public static IServiceCollection AddHonuaStaticMap(
        this IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = CaptureSnapshot(configure);
        ValidatePositiveByteLimit(snapshot.StaticMapMaxResponseBytes, nameof(HonuaGeoServicesClientOptions.StaticMapMaxResponseBytes));

        TryAddGeoServicesOptions(services, snapshot);
        var httpBuilder = AddGeoServicesHttpClient(services, StaticMapHttpClientName, snapshot);
        services.AddTransient(sp =>
            new HonuaStaticMapClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(StaticMapHttpClientName),
                snapshot));
        services.AddTransient<IHonuaStaticMapClient>(sp => sp.GetRequiredService<HonuaStaticMapClient>());

        httpBuilder.ConfigureHonuaRestHttpClient(snapshot, ConfigureGeoServicesRetry);
        return services;
    }

    /// <summary>Registers the Honua PrintingTools GPServer client with the DI container.</summary>
    public static IServiceCollection AddHonuaPrinting(
        this IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = CaptureSnapshot(configure);
        ValidatePositiveByteLimit(snapshot.PrintingMaxResponseBytes, nameof(HonuaGeoServicesClientOptions.PrintingMaxResponseBytes));
        ValidatePrintingServiceId(snapshot.PrintingServiceId);

        TryAddGeoServicesOptions(services, snapshot);
        var httpBuilder = AddGeoServicesHttpClient(services, PrintingHttpClientName, snapshot);
        services.AddTransient(sp =>
            new HonuaPrintingClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(PrintingHttpClientName),
                snapshot));
        services.AddTransient<IHonuaPrintingClient>(sp => sp.GetRequiredService<HonuaPrintingClient>());

        httpBuilder.ConfigureHonuaRestHttpClient(snapshot, ConfigureGeoServicesRetry);
        return services;
    }

    /// <summary>Registers the Honua <c>/sharing/rest</c> Portal facade client with a scoped token holder and resilient FeatureServer handler.</summary>
    public static IServiceCollection AddHonuaPortal(
        this IServiceCollection services,
        Action<HonuaPortalClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = new HonuaPortalClientOptions();
        configure(snapshot);
        var address = snapshot.ValidateAndResolveAddress();

        services.TryAddSingleton<IOptions<HonuaPortalClientOptions>>(Options.Create(snapshot));
        services.AddScoped(_ => new PortalTokenStore(snapshot.Token));
        var httpBuilder = services.AddHttpClient(PortalHttpClientName, client =>
        {
            client.BaseAddress = address.SharingRestAddress;
            client.Timeout = Honua.Sdk.Abstractions.HonuaResilienceTimeouts.HttpClientTimeout(
                snapshot.Timeout,
                snapshot.EnableRetry);
        })
        .AddHttpMessageHandler(_ => new HonuaPortalAuthHandler(snapshot, address.RootAddress));

        var featureServerOptions = new PortalFeatureServerRestOptions(
            snapshot,
            () => HonuaPortalClient.CreateValidatedFeatureServerPrimaryHandler(snapshot.PrimaryHttpMessageHandlerFactory));
        services.AddHttpClient(PortalFeatureServerPrimaryHttpClientName)
            .ConfigureHonuaRestHttpClient(featureServerOptions, ConfigureGeoServicesRetry);

        services.AddTransient(sp => new HonuaPortalClient(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(PortalHttpClientName),
            snapshot,
            new PortalClientServices(
                sp.GetRequiredService<IHttpMessageHandlerFactory>(),
                sp.GetRequiredService<PortalTokenStore>())));
        services.AddTransient<IHonuaPortalClient>(sp => sp.GetRequiredService<HonuaPortalClient>());

        httpBuilder.ConfigureHonuaRestHttpClient(snapshot);
        return services;
    }

    private sealed class PortalFeatureServerRestOptions(
        HonuaPortalClientOptions inner,
        Func<HttpMessageHandler> primaryHandlerFactory) : IHonuaClientOptions
    {
        public Uri? BaseAddress
        {
            get => inner.BaseAddress;
            set => inner.BaseAddress = value;
        }

        public TimeSpan Timeout
        {
            get => inner.Timeout;
            set => inner.Timeout = value;
        }

        public bool EnableRetry
        {
            get => inner.EnableRetry;
            set => inner.EnableRetry = value;
        }

        public int MaxRetryAttempts
        {
            get => inner.MaxRetryAttempts;
            set => inner.MaxRetryAttempts = value;
        }

        public Func<HttpMessageHandler>? PrimaryHttpMessageHandlerFactory
        {
            get => primaryHandlerFactory;
            set => _ = value;
        }
    }

    private static void ConfigureGeoServicesRetry(HttpRetryStrategyOptions retry)
    {
        // Retry idempotent methods plus the idempotent /query POST fallback, honor
        // Honua-Retryable: false on 503 responses, and retry HTTP 200 GeoServices error
        // envelopes carrying 429/503 or Honua-Retryable: true (honoring Retry-After).
        retry.ShouldHandle = args => GeoServicesRetryPolicy.ShouldRetryAsync(
            args.Outcome,
            args.Context.GetRequestMessage(),
            args.Context.CancellationToken);
        retry.DelayGenerator = args => GeoServicesRetryPolicy.TryGetRetryDelayAsync(
            args.Outcome.Result,
            args.Context.CancellationToken);
    }

    private static HonuaGeoServicesClientOptions CaptureSnapshot(Action<HonuaGeoServicesClientOptions> configure)
    {
        var snapshot = new HonuaGeoServicesClientOptions();
        configure(snapshot);
        HonuaGeoServicesClientOptions.ValidateBaseAddress(snapshot.BaseAddress);
        HonuaGeoServicesClientOptions.ValidateTimeout(snapshot.Timeout);
        return snapshot;
    }

    private static void TryAddGeoServicesOptions(IServiceCollection services, HonuaGeoServicesClientOptions snapshot)
    {
        // Keep a first-registration IOptions<T> fallback for consumers that resolve
        // options directly; typed GeoServices clients use their own captured snapshot.
        services.TryAddSingleton<IOptions<HonuaGeoServicesClientOptions>>(Options.Create(snapshot));
        services.TryAddTransient<HonuaGeoServicesAuthHandler>();
    }

    private static IHttpClientBuilder AddGeoServicesHttpClient(
        IServiceCollection services,
        string name,
        HonuaGeoServicesClientOptions snapshot)
        => services.AddHttpClient(name, client =>
        {
            client.BaseAddress = snapshot.BaseAddress;
            client.Timeout = Honua.Sdk.Abstractions.HonuaResilienceTimeouts.HttpClientTimeout(
                snapshot.Timeout,
                snapshot.EnableRetry);
        })
        .AddHttpMessageHandler(_ => new HonuaGeoServicesAuthHandler(snapshot));

    private static void ValidatePositiveByteLimit(long limit, string propertyName)
    {
        if (limit <= 0)
        {
            throw new HonuaConfigurationException($"{propertyName} must be greater than zero.");
        }
    }

    private static void ValidatePrintingServiceId(string? serviceId)
    {
        if (string.IsNullOrWhiteSpace(serviceId)
            || !HonuaFeatureServerClient.AreValidServiceIdSegments(serviceId.Trim().Trim('/').Split('/')))
        {
            throw new HonuaConfigurationException(
                "PrintingServiceId must be one or more non-empty folder/name segments without '.' or '..'.");
        }
    }
}
