// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Honua.Sdk.Field;
using Honua.Sdk.Field.Forms;
using Honua.Sdk.Field.Tasks;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Root-namespace dependency injection helpers for Honua Field HTTP clients.</summary>
public static class HonuaFieldServiceCollectionExtensions
{
    private static readonly FieldClientSpec WorkTaskSpec = new(
        "Honua.Sdk.Field.WorkTask",
        nameof(WorkTaskClient),
        "field-tasks");

    private static readonly FieldClientSpec PublishedFormSubmissionSpec = new(
        "Honua.Sdk.Field.PublishedFormSubmission",
        nameof(PublishedFormSubmissionClient),
        "field-forms");

    /// <summary>Registers <see cref="WorkTaskClient"/> with Honua authentication, telemetry, and resilience handlers.</summary>
    public static IServiceCollection AddHonuaWorkTask(
        this IServiceCollection services,
        Action<HonuaFieldClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        RegisterFieldHttpClient(services, WorkTaskSpec, configure);
        services.AddTransient(sp =>
            new WorkTaskClient(sp.GetRequiredService<IHttpClientFactory>().CreateClient(WorkTaskSpec.ClientName)));
        return services;
    }

    /// <summary>Registers <see cref="WorkTaskClient"/> targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaWorkTask(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaFieldClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaWorkTask(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers <see cref="WorkTaskClient"/> configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaWorkTask(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaFieldClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaWorkTask(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers <see cref="PublishedFormSubmissionClient"/> with Honua authentication, telemetry, and resilience handlers.</summary>
    public static IServiceCollection AddHonuaPublishedFormSubmission(
        this IServiceCollection services,
        Action<HonuaFieldClientOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        RegisterFieldHttpClient(services, PublishedFormSubmissionSpec, configure);
        services.AddTransient(sp =>
            new PublishedFormSubmissionClient(
                sp.GetRequiredService<IHttpClientFactory>().CreateClient(PublishedFormSubmissionSpec.ClientName)));
        return services;
    }

    /// <summary>Registers <see cref="PublishedFormSubmissionClient"/> targeting <paramref name="baseAddress"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaPublishedFormSubmission(
        this IServiceCollection services,
        Uri baseAddress,
        Action<HonuaFieldClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(baseAddress);
        return services.AddHonuaPublishedFormSubmission(options =>
        {
            options.BaseAddress = baseAddress;
            configure?.Invoke(options);
        });
    }

    /// <summary>Registers <see cref="PublishedFormSubmissionClient"/> configured from an <see cref="IConfigurationSection"/> with optional overrides.</summary>
    public static IServiceCollection AddHonuaPublishedFormSubmission(
        this IServiceCollection services,
        IConfigurationSection configurationSection,
        Action<HonuaFieldClientOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(configurationSection);
        return services.AddHonuaPublishedFormSubmission(options =>
        {
            HonuaOptionsRegistration.BindAuthenticatedOptions(configurationSection, options);
            configure?.Invoke(options);
        });
    }

    private static void RegisterFieldHttpClient(
        IServiceCollection services,
        FieldClientSpec spec,
        Action<HonuaFieldClientOptions> configure)
    {
        var snapshot = HonuaOptionsRegistration.CaptureAndRegisterNamed(
            services,
            spec.ClientName,
            new HonuaNamedOptionsRegistration<HonuaFieldClientOptions>(configure, HonuaFieldClientOptions.Validate));
        HonuaOptionsRegistration.RegisterNamedOrigin<HonuaFieldClientOptions>(services, spec.OriginLabel, spec.ClientName);

        var httpBuilder = services.AddHttpClient(spec.ClientName, (sp, client) =>
        {
            var options = sp.GetRequiredService<IOptionsMonitor<HonuaFieldClientOptions>>().Get(spec.ClientName);
            client.BaseAddress = options.BaseAddress;
            client.Timeout = HonuaResilienceTimeouts.HttpClientTimeout(options.Timeout, options.EnableRetry);
        })
        .AddHttpMessageHandler(sp => new HonuaAuthHandler<HonuaFieldClientOptions>(
            sp.GetRequiredService<IOptionsMonitor<HonuaFieldClientOptions>>().Get(spec.ClientName),
            spec.ProtocolLabel,
            HonuaFieldClientOptions.ValidateBaseAddress));

        httpBuilder.ConfigureNamedHonuaRestHttpClient(
            spec.ClientName,
            new HonuaNamedHttpOptions<HonuaFieldClientOptions>(snapshot));
    }

    private readonly record struct FieldClientSpec(string ClientName, string OriginLabel, string ProtocolLabel);
}
