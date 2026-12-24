// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions.Authentication;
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

/// <summary>Extension methods for registering Honua GeoServices clients with dependency injection.</summary>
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

    /// <summary>Registers the Honua FeatureServer client and shared feature interfaces with the DI container.</summary>
    public static IServiceCollection AddHonuaFeatureServer(
        this IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = RegisterGeoServicesNamedOptions(services, FeatureServerHttpClientName, new(configure, ValidateFeatureServerOptions));
        HonuaOptionsRegistration.RegisterNamedOrigin<HonuaGeoServicesClientOptions>(
            services, nameof(IHonuaFeatureServerClient), FeatureServerHttpClientName);

        var httpBuilder = AddGeoServicesHttpClient(services, FeatureServerHttpClientName);
        services.AddTransient(sp =>
            new HonuaFeatureServerClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(FeatureServerHttpClientName),
                new HonuaFeatureServerClientOptions
                {
                    MaxResponseBytes = GetNamedOptions(sp, FeatureServerHttpClientName).FeatureServerMaxResponseBytes,
                }));
        RegisterFeatureServerInterfaces(services);

        httpBuilder.ConfigureNamedHonuaRestHttpClient(
            FeatureServerHttpClientName,
            new HonuaNamedHttpOptions<HonuaGeoServicesClientOptions>(snapshot, GeoServicesRetryRules));
        return services;
    }

    /// <summary>Registers the Honua GeoServices NAServer routing client with the DI container.</summary>
    public static IServiceCollection AddHonuaRouting(
        this IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = RegisterGeoServicesNamedOptions(services, RoutingHttpClientName, new(configure, ValidateGeoServicesOptions));
        var httpBuilder = AddGeoServicesHttpClient(services, RoutingHttpClientName);
        services.AddTransient(sp =>
            new HonuaRoutingClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(RoutingHttpClientName),
                GetNamedOptions(sp, RoutingHttpClientName)));
        services.AddTransient<IHonuaRoutingClient>(sp => sp.GetRequiredService<HonuaRoutingClient>());

        httpBuilder.ConfigureNamedHonuaRestHttpClient(
            RoutingHttpClientName,
            new HonuaNamedHttpOptions<HonuaGeoServicesClientOptions>(snapshot, GeoServicesRetryRules));
        return services;
    }

    /// <summary>Registers the Honua GeoServices ImageServer client and raster data adapters with the DI container.</summary>
    public static IServiceCollection AddHonuaImageServer(
        this IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = RegisterGeoServicesNamedOptions(services, ImageServerHttpClientName, new(configure, ValidateGeoServicesOptions));
        var httpBuilder = AddGeoServicesHttpClient(services, ImageServerHttpClientName);
        services.AddTransient(sp =>
            new HonuaImageServerClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(ImageServerHttpClientName)));
        RegisterImageServerRasterAdapters(services);

        httpBuilder.ConfigureNamedHonuaRestHttpClient(
            ImageServerHttpClientName,
            new HonuaNamedHttpOptions<HonuaGeoServicesClientOptions>(snapshot, GeoServicesRetryRules));
        return services;
    }

    /// <summary>Registers the Honua GeoServices GeometryServer client with the DI container.</summary>
    public static IServiceCollection AddHonuaGeometryServer(
        this IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = RegisterGeoServicesNamedOptions(services, GeometryServerHttpClientName, new(configure, ValidateGeoServicesOptions));
        var httpBuilder = AddGeoServicesHttpClient(services, GeometryServerHttpClientName);
        services.AddTransient(sp =>
            new HonuaGeometryServerClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(GeometryServerHttpClientName),
                GetNamedOptions(sp, GeometryServerHttpClientName)));

        httpBuilder.ConfigureNamedHonuaRestHttpClient(
            GeometryServerHttpClientName,
            new HonuaNamedHttpOptions<HonuaGeoServicesClientOptions>(snapshot, GeoServicesRetryRules));
        return services;
    }

    /// <summary>Registers the Honua StaticMap client with the DI container.</summary>
    public static IServiceCollection AddHonuaStaticMap(
        this IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = RegisterGeoServicesNamedOptions(services, StaticMapHttpClientName, new(configure, ValidateStaticMapOptions));
        var httpBuilder = AddGeoServicesHttpClient(services, StaticMapHttpClientName);
        services.AddTransient(sp =>
            new HonuaStaticMapClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(StaticMapHttpClientName),
                GetNamedOptions(sp, StaticMapHttpClientName)));
        services.AddTransient<IHonuaStaticMapClient>(sp => sp.GetRequiredService<HonuaStaticMapClient>());

        httpBuilder.ConfigureNamedHonuaRestHttpClient(
            StaticMapHttpClientName,
            new HonuaNamedHttpOptions<HonuaGeoServicesClientOptions>(snapshot, GeoServicesRetryRules));
        return services;
    }

    /// <summary>Registers the Honua PrintingTools GPServer client with the DI container.</summary>
    public static IServiceCollection AddHonuaPrinting(
        this IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = RegisterGeoServicesNamedOptions(services, PrintingHttpClientName, new(configure, ValidatePrintingOptions));
        var httpBuilder = AddGeoServicesHttpClient(services, PrintingHttpClientName);
        services.AddTransient(sp =>
            new HonuaPrintingClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(PrintingHttpClientName),
                GetNamedOptions(sp, PrintingHttpClientName)));
        services.AddTransient<IHonuaPrintingClient>(sp => sp.GetRequiredService<HonuaPrintingClient>());

        httpBuilder.ConfigureNamedHonuaRestHttpClient(
            PrintingHttpClientName,
            new HonuaNamedHttpOptions<HonuaGeoServicesClientOptions>(snapshot, GeoServicesRetryRules));
        return services;
    }

    /// <summary>Registers the Honua <c>/sharing/rest</c> Portal facade client as a scoped service matching its scoped token holder.</summary>
    public static IServiceCollection AddHonuaPortal(
        this IServiceCollection services,
        Action<HonuaPortalClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(
            services, configure, static o => _ = o.ValidateAndResolveAddress());
        HonuaOptionsRegistration.RegisterOrigin<HonuaPortalClientOptions>(services, nameof(IHonuaPortalClient));

        services.AddScoped(sp => new PortalTokenStore(sp.GetRequiredService<IOptions<HonuaPortalClientOptions>>().Value.Token));
        var httpBuilder = services.AddHttpClient(PortalHttpClientName, (sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaPortalClientOptions>>().Value;
            var address = options.ValidateAndResolveAddress();
            client.BaseAddress = address.SharingRestAddress;
        })
        .AddHttpMessageHandler(sp =>
        {
            var options = sp.GetRequiredService<IOptions<HonuaPortalClientOptions>>().Value;
            return new HonuaPortalAuthHandler(options, options.ValidateAndResolveAddress().RootAddress);
        });

        services.AddSingleton<IOptions<PortalFeatureServerRestOptions>>(sp =>
            Options.Create(new PortalFeatureServerRestOptions(
                sp.GetRequiredService<IOptions<HonuaPortalClientOptions>>().Value)));
        services.AddHttpClient(PortalFeatureServerPrimaryHttpClientName)
            .ConfigureHonuaRestHttpClient<PortalFeatureServerRestOptions>(
                new PortalFeatureServerRestOptions(snapshot),
                GeoServicesRetryRules);

        services.AddScoped(sp => new HonuaPortalClient(
            sp.GetRequiredService<IHttpClientFactory>().CreateClient(PortalHttpClientName),
            sp.GetRequiredService<IOptions<HonuaPortalClientOptions>>().Value,
            new PortalClientServices(
                sp.GetRequiredService<IHttpMessageHandlerFactory>(),
                sp.GetRequiredService<PortalTokenStore>())));
        services.AddScoped<IHonuaPortalClient>(sp => sp.GetRequiredService<HonuaPortalClient>());

        httpBuilder.ConfigureHonuaRestHttpClient<HonuaPortalClientOptions>(snapshot);
        return services;
    }

    private static void RegisterFeatureServerInterfaces(IServiceCollection services)
    {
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
    }

    private static void RegisterImageServerRasterAdapters(IServiceCollection services)
    {
        services.AddTransient<HonuaImageServerRasterDataClient>();
        services.AddTransient<IHonuaRasterDataClient>(
            sp => sp.GetRequiredService<HonuaImageServerRasterDataClient>());
        services.AddKeyedTransient<IHonuaRasterDataClient>(
            HonuaRasterProviderKeys.ImageServer,
            (sp, _) => sp.GetRequiredService<HonuaImageServerRasterDataClient>());
        services.AddKeyedTransient<IHonuaRasterDataClient>(
            "honua.geoservices.imageserver",
            (sp, _) => sp.GetRequiredService<HonuaImageServerRasterDataClient>());
    }

    private static HonuaGeoServicesClientOptions RegisterGeoServicesNamedOptions(
        IServiceCollection services,
        string name,
        HonuaNamedOptionsRegistration<HonuaGeoServicesClientOptions> registration)
    {
        var snapshot = HonuaOptionsRegistration.CaptureAndRegisterNamed(services, name, registration);
        if (!services.Any(d => d.ServiceType == typeof(IConfigureOptions<HonuaGeoServicesClientOptions>)
            && d.ImplementationInstance is ConfigureNamedOptions<HonuaGeoServicesClientOptions> named
            && named.Name == Options.DefaultName))
        {
            services.AddOptions<HonuaGeoServicesClientOptions>().Configure(registration.Configure);
        }

        return snapshot;
    }

    private static HonuaGeoServicesClientOptions GetNamedOptions(IServiceProvider sp, string name)
        => sp.GetRequiredService<IOptionsMonitor<HonuaGeoServicesClientOptions>>().Get(name);

    private static void ValidateFeatureServerOptions(HonuaGeoServicesClientOptions options)
    {
        ValidateGeoServicesOptions(options);
        HonuaClientOptionsValidation.ValidateSizeLimit(
            options.FeatureServerMaxResponseBytes, nameof(HonuaGeoServicesClientOptions.FeatureServerMaxResponseBytes));
    }

    private static void ValidateStaticMapOptions(HonuaGeoServicesClientOptions options)
    {
        ValidateGeoServicesOptions(options);
        if (options.StaticMapMaxResponseBytes <= 0)
        {
            throw new HonuaConfigurationException($"{nameof(HonuaGeoServicesClientOptions.StaticMapMaxResponseBytes)} must be greater than zero.");
        }
    }

    private static void ValidatePrintingOptions(HonuaGeoServicesClientOptions options)
    {
        ValidateGeoServicesOptions(options);
        if (options.PrintingMaxResponseBytes <= 0)
        {
            throw new HonuaConfigurationException($"{nameof(HonuaGeoServicesClientOptions.PrintingMaxResponseBytes)} must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(options.PrintingServiceId)
            || !HonuaFeatureServerClient.AreValidServiceIdSegments(options.PrintingServiceId.Trim().Trim('/').Split('/')))
        {
            throw new HonuaConfigurationException(
                "PrintingServiceId must be one or more non-empty folder/name segments without '.' or '..'.");
        }
    }

    private static void ValidateGeoServicesOptions(HonuaGeoServicesClientOptions options)
    {
        HonuaGeoServicesClientOptions.ValidateBaseAddress(options.BaseAddress);
        HonuaGeoServicesClientOptions.ValidateTimeout(options.Timeout);
    }

    private static IHttpClientBuilder AddGeoServicesHttpClient(IServiceCollection services, string name)
        => services.AddHttpClient(name, (sp, client) =>
        {
            var options = GetNamedOptions(sp, name);
            client.BaseAddress = options.BaseAddress;
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaGeoServicesClientOptions>(GetNamedOptions(sp, name), "geoservices", HonuaGeoServicesClientOptions.ValidateBaseAddress));

    private static HonuaRetryRules GeoServicesRetryRules => new(ConfigureGeoServicesRetry, GeoServicesRetryPolicy.IsRetryableRequest);

    private static void ConfigureGeoServicesRetry(HttpRetryStrategyOptions retry)
    {
        retry.ShouldHandle = args => GeoServicesRetryPolicy.ShouldRetryAsync(
            args.Outcome,
            args.Context.GetRequestMessage(),
            args.Context.CancellationToken);
        retry.DelayGenerator = args => GeoServicesRetryPolicy.TryGetRetryDelayAsync(
            args.Outcome.Result,
            args.Context.CancellationToken);
    }

    internal sealed class PortalFeatureServerRestOptions(HonuaPortalClientOptions inner) : IHonuaClientOptions
    {
        public PortalFeatureServerRestOptions()
            : this(new HonuaPortalClientOptions())
        {
        }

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

        public TimeSpan? TotalTimeout
        {
            get => inner.TotalTimeout;
            set => inner.TotalTimeout = value;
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
            get => CreateValidatedPrimaryHandler;
            set => inner.PrimaryHttpMessageHandlerFactory = value;
        }

        private HttpMessageHandler CreateValidatedPrimaryHandler()
            => HonuaPortalClient.CreateValidatedFeatureServerPrimaryHandler(inner.PrimaryHttpMessageHandlerFactory);
    }
}
