// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.OgcFeatures.Internal;

internal sealed record OgcRestClientSpec<TOptions>(
    string ProtocolTag,
    Action<TOptions> ValidateOptions,
    Action<Uri?> ValidateBaseAddress)
    where TOptions : HonuaAuthenticatedClientOptionsBase;

internal static class OgcRestRegistrationHelper
{
    public static IServiceCollection RegisterTypedClient<
        TService,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TImplementation,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        IServiceCollection services,
        Action<TOptions> configure,
        OgcRestClientSpec<TOptions> spec)
        where TService : class
        where TImplementation : class, TService
        where TOptions : HonuaAuthenticatedClientOptionsBase, new()
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var snapshot = HonuaOptionsRegistration.CaptureAndRegister(services, configure, spec.ValidateOptions);
        HonuaOptionsRegistration.RegisterOrigin<TOptions>(services, typeof(TService).Name);
        var httpBuilder = services.AddHttpClient<TImplementation>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<TOptions>>().Value;
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<TOptions>(
            sp.GetRequiredService<IOptions<TOptions>>().Value,
            spec.ProtocolTag,
            spec.ValidateBaseAddress));

        services.AddTransient<TService>(sp => sp.GetRequiredService<TImplementation>());
        httpBuilder.ConfigureHonuaRestHttpClient<TOptions>(snapshot);
        return services;
    }

    public static string? ReadNonEmptyString(IConfigurationSection section, string key)
    {
        var raw = section[key];
        return string.IsNullOrWhiteSpace(raw) ? null : raw;
    }

    public static long? ReadInt64(IConfigurationSection section, string key)
        => long.TryParse(section[key], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    public static int? ReadInt32(IConfigurationSection section, string key)
        => int.TryParse(section[key], NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
}
