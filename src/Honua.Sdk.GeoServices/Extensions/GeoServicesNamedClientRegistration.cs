// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;
using Polly;

namespace Honua.Sdk.GeoServices.Extensions;

internal readonly record struct GeoServicesClientRegistration<TClient>(
    string HttpClientName,
    Func<HttpClient, TClient> Factory);

internal static class GeoServicesNamedClientRegistration
{
    public static IServiceCollection Register<TClient, TInterface>(
        IServiceCollection services,
        Action<HonuaGeoServicesClientOptions> configure,
        GeoServicesClientRegistration<TClient> registration)
        where TClient : class, TInterface
        where TInterface : class
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var name = registration.HttpClientName;
        var snapshot = HonuaOptionsRegistration.CaptureAndRegisterNamed(
            services,
            name,
            new HonuaNamedOptionsRegistration<HonuaGeoServicesClientOptions>(configure, ValidateOptions));
        HonuaOptionsRegistration.RegisterNamedOrigin<HonuaGeoServicesClientOptions>(
            services, typeof(TInterface).Name, name);

        var httpBuilder = services.AddHttpClient(name, (sp, client) =>
        {
            var options = GetOptions(sp, name);
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaGeoServicesClientOptions>(
            GetOptions(sp, name), "geoservices", HonuaGeoServicesClientOptions.ValidateBaseAddress));

        services.AddTransient(sp => registration.Factory(sp.GetRequiredService<IHttpClientFactory>().CreateClient(name)));
        services.AddTransient<TInterface>(sp => sp.GetRequiredService<TClient>());

        httpBuilder.ConfigureNamedHonuaRestHttpClient(
            name,
            new HonuaNamedHttpOptions<HonuaGeoServicesClientOptions>(snapshot, ConfigureRetry));
        return services;
    }

    private static HonuaGeoServicesClientOptions GetOptions(IServiceProvider serviceProvider, string name)
        => serviceProvider.GetRequiredService<IOptionsMonitor<HonuaGeoServicesClientOptions>>().Get(name);

    private static void ValidateOptions(HonuaGeoServicesClientOptions options)
    {
        HonuaGeoServicesClientOptions.ValidateBaseAddress(options.BaseAddress);
        HonuaGeoServicesClientOptions.ValidateTimeout(options.Timeout);
    }

    private static void ConfigureRetry(HttpRetryStrategyOptions retry)
    {
        retry.ShouldHandle = args => GeoServicesRetryPolicy.ShouldRetryAsync(
            args.Outcome,
            args.Context.GetRequestMessage(),
            args.Context.CancellationToken);
        retry.DelayGenerator = args => GeoServicesRetryPolicy.TryGetRetryDelayAsync(
            args.Outcome.Result,
            args.Context.CancellationToken);
    }
}
