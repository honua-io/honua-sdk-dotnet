// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Internal.Http;

internal readonly record struct HonuaBoundAuthOptions(
    string? ApiKey,
    string? BearerToken,
    string? AuthenticationAudience,
    IReadOnlyList<string>? AuthenticationScopes);

internal readonly record struct HonuaNamedOptionsRegistration<TOptions>(
    Action<TOptions> Configure,
    Action<TOptions> Validate);

internal static class HonuaOptionsRegistration
{
    public static TOptions CaptureAndRegister<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        IServiceCollection services,
        Action<TOptions> configure,
        Action<TOptions> validate)
        where TOptions : class, new()
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(validate);

        var snapshot = new TOptions();
        configure(snapshot);
        validate(snapshot);

        services.AddOptions<TOptions>()
            .Configure(configure)
            .Validate(options => TryValidate(options, validate), $"Invalid {typeof(TOptions).Name} configuration.")
            .ValidateOnStart();

        return snapshot;
    }

    public static TOptions CaptureAndRegisterNamed<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        IServiceCollection services,
        string name,
        HonuaNamedOptionsRegistration<TOptions> registration)
        where TOptions : class, new()
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(registration.Configure);
        ArgumentNullException.ThrowIfNull(registration.Validate);

        var snapshot = new TOptions();
        registration.Configure(snapshot);
        registration.Validate(snapshot);

        services.AddOptions<TOptions>(name)
            .Configure(registration.Configure)
            .Validate(options => TryValidate(options, registration.Validate), $"Invalid {typeof(TOptions).Name} configuration.")
            .ValidateOnStart();

        return snapshot;
    }

    public static void RegisterOrigin<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(IServiceCollection services, string clientKey)
        where TOptions : class, IHonuaClientOptions
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton(new HonuaClientOrigin(
            clientKey,
            static sp => sp.GetService<IOptions<TOptions>>()?.Value.BaseAddress));
    }

    public static void RegisterNamedOrigin<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(IServiceCollection services, string clientKey, string optionsName)
        where TOptions : class, IHonuaClientOptions
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton(new HonuaClientOrigin(
            clientKey,
            sp => sp.GetService<IOptionsMonitor<TOptions>>()?.Get(optionsName).BaseAddress));
    }

    public static HonuaBoundAuthOptions BindBaseOptions(IConfigurationSection section, HonuaClientOptionsBase target)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(target);

        TryReadUri(section, nameof(HonuaClientOptionsBase.BaseAddress), uri => target.BaseAddress = uri);
        TryReadTimeSpan(section, nameof(HonuaClientOptionsBase.Timeout), value => target.Timeout = value);
        TryReadBool(section, nameof(HonuaClientOptionsBase.EnableRetry), value => target.EnableRetry = value);
        TryReadInt(section, nameof(HonuaClientOptionsBase.MaxRetryAttempts), value => target.MaxRetryAttempts = value);

        return new HonuaBoundAuthOptions(
            ReadString(section, nameof(IHonuaAuthenticationOptions.ApiKey)),
            ReadString(section, nameof(IHonuaAuthenticationOptions.BearerToken)),
            ReadString(section, nameof(IHonuaAuthenticationOptions.AuthenticationAudience)),
            ReadScopes(section));
    }

    private static bool TryValidate<TOptions>(TOptions options, Action<TOptions> validate)
    {
        try
        {
            validate(options);
            return true;
        }
        catch (HonuaConfigurationException)
        {
            return false;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static string? ReadString(IConfigurationSection section, string key)
    {
        var raw = section[key];
        return string.IsNullOrWhiteSpace(raw) ? null : raw;
    }

    private static void TryReadUri(IConfigurationSection section, string key, Action<Uri> assign)
    {
        var raw = section[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri))
        {
            throw new HonuaConfigurationException($"Configuration value '{section.Path}:{key}' must be a valid absolute URI.");
        }

        assign(uri);
    }

    private static void TryReadBool(IConfigurationSection section, string key, Action<bool> assign)
    {
        var raw = section[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        if (!bool.TryParse(raw, out var parsed))
        {
            throw new HonuaConfigurationException($"Configuration value '{section.Path}:{key}' must be a valid boolean.");
        }

        assign(parsed);
    }

    private static void TryReadInt(IConfigurationSection section, string key, Action<int> assign)
    {
        var raw = section[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            throw new HonuaConfigurationException($"Configuration value '{section.Path}:{key}' must be a valid integer.");
        }

        assign(parsed);
    }

    private static void TryReadTimeSpan(IConfigurationSection section, string key, Action<TimeSpan> assign)
    {
        var raw = section[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        if (!TimeSpan.TryParse(raw, CultureInfo.InvariantCulture, out var parsed))
        {
            throw new HonuaConfigurationException($"Configuration value '{section.Path}:{key}' must be a valid TimeSpan.");
        }

        assign(parsed);
    }

    private static string[]? ReadScopes(IConfigurationSection section)
    {
        var scopesSection = section.GetSection(nameof(IHonuaAuthenticationOptions.AuthenticationScopes));
        if (!scopesSection.Exists())
        {
            return null;
        }

        var children = scopesSection
            .GetChildren()
            .Select(child => child.Value)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value!.Trim())
            .ToArray();

        if (children.Length > 0)
        {
            return children;
        }

        if (string.IsNullOrWhiteSpace(scopesSection.Value))
        {
            return null;
        }

        return scopesSection.Value
            .Split([',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
