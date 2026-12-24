// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Abstractions.Authentication;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Honua.Sdk.Internal.Http;

internal readonly record struct HonuaNamedOptionsRegistration<TOptions>(
    Action<TOptions> Configure,
    Action<TOptions> Validate);

internal sealed class HonuaOptionsSeed<TOptions>(string name, TOptions instance)
    where TOptions : class
{
    public string Name { get; } = name;
    public TOptions Instance { get; } = instance;
    public object SyncRoot { get; } = new();
    public bool Initialized { get; set; }
}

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

        return CaptureAndRegisterCore(services, Options.DefaultName, new HonuaNamedOptionsRegistration<TOptions>(configure, validate));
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

        return CaptureAndRegisterCore(services, name, registration);
    }

    private static TOptions CaptureAndRegisterCore<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        IServiceCollection services,
        string name,
        HonuaNamedOptionsRegistration<TOptions> registration)
        where TOptions : class, new()
    {
        var snapshot = new TOptions();
        registration.Configure(snapshot);
        registration.Validate(snapshot);

        services.AddSingleton(new HonuaOptionsSeed<TOptions>(name, snapshot));
        services.TryAddTransient<IOptionsFactory<TOptions>, HonuaSeededOptionsFactory<TOptions>>();
        services.AddOptions<TOptions>(name)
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

    public static void BindAuthenticatedOptions<TOptions>(IConfigurationSection section, TOptions target)
        where TOptions : HonuaAuthenticatedClientOptionsBase
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(target);

        TryReadUri(section, nameof(HonuaClientOptionsBase.BaseAddress), uri => target.BaseAddress = uri);
        TryReadTimeSpan(section, nameof(HonuaClientOptionsBase.Timeout), value => target.Timeout = value);
        TryReadTimeSpan(section, nameof(HonuaClientOptionsBase.TotalTimeout), value => target.TotalTimeout = value);
        TryReadBool(section, nameof(HonuaClientOptionsBase.EnableRetry), value => target.EnableRetry = value);
        TryReadInt(section, nameof(HonuaClientOptionsBase.MaxRetryAttempts), value => target.MaxRetryAttempts = value);
        TryReadInt(section, nameof(HonuaClientOptionsBase.RetryCount), value => target.RetryCount = value);

        if (ReadString(section, nameof(IHonuaAuthenticationOptions.ApiKey)) is { } apiKey)
        {
            target.ApiKey = apiKey;
        }

        if (ReadString(section, nameof(IHonuaAuthenticationOptions.BearerToken)) is { } bearerToken)
        {
            target.BearerToken = bearerToken;
        }

        if (ReadString(section, nameof(IHonuaAuthenticationOptions.AuthenticationAudience)) is { } audience)
        {
            target.AuthenticationAudience = audience;
        }

        if (ReadScopes(section) is { } scopes)
        {
            target.AuthenticationScopes = scopes;
        }
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Instantiated by dependency injection.")]
    private sealed class HonuaSeededOptionsFactory<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicParameterlessConstructor)] TOptions>(
        IServiceProvider serviceProvider)
        : IOptionsFactory<TOptions>
        where TOptions : class
    {
        private readonly IEnumerable<IConfigureOptions<TOptions>> _setups =
            serviceProvider.GetServices<IConfigureOptions<TOptions>>();
        private readonly IEnumerable<IPostConfigureOptions<TOptions>> _postConfigures =
            serviceProvider.GetServices<IPostConfigureOptions<TOptions>>();
        private readonly IEnumerable<IValidateOptions<TOptions>> _validations =
            serviceProvider.GetServices<IValidateOptions<TOptions>>();
        private readonly IEnumerable<HonuaOptionsSeed<TOptions>> _seeds =
            serviceProvider.GetServices<HonuaOptionsSeed<TOptions>>();
        private readonly OptionsFactory<TOptions> _fallback = new(
            serviceProvider.GetServices<IConfigureOptions<TOptions>>(),
            serviceProvider.GetServices<IPostConfigureOptions<TOptions>>(),
            serviceProvider.GetServices<IValidateOptions<TOptions>>());

        public TOptions Create(string name)
        {
            var seed = FindLastSeed(name);
            if (seed is null)
            {
                return _fallback.Create(name);
            }

            lock (seed.SyncRoot)
            {
                if (!seed.Initialized)
                {
                    ApplyAndValidate(name, seed.Instance);
                    seed.Initialized = true;
                }

                return seed.Instance;
            }
        }

        private HonuaOptionsSeed<TOptions>? FindLastSeed(string name)
        {
            HonuaOptionsSeed<TOptions>? match = null;
            foreach (var seed in _seeds)
            {
                if (string.Equals(seed.Name, name, StringComparison.Ordinal))
                {
                    match = seed;
                }
            }

            return match;
        }

        private void ApplyAndValidate(string name, TOptions options)
        {
            foreach (var setup in _setups)
            {
                if (setup is IConfigureNamedOptions<TOptions> named)
                {
                    named.Configure(name, options);
                }
                else if (string.Equals(name, Options.DefaultName, StringComparison.Ordinal))
                {
                    setup.Configure(options);
                }
            }

            foreach (var post in _postConfigures)
            {
                post.PostConfigure(name, options);
            }

            ValidateSeed(name, options);
        }

        private void ValidateSeed(string name, TOptions options)
        {
            List<string>? failures = null;
            foreach (var validation in _validations)
            {
                var result = validation.Validate(name, options);
                if (result is { Failed: true })
                {
                    failures ??= [];
                    failures.AddRange(result.Failures);
                }
            }

            if (failures is { Count: > 0 })
            {
                throw new OptionsValidationException(name, typeof(TOptions), failures);
            }
        }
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

    public static Uri[] ReadUris(IConfigurationSection section, string key)
    {
        var uris = new List<Uri>();
        var values = section.GetSection(key);
        foreach (var child in values.GetChildren())
        {
            TryReadUri(values, child.Key, uris.Add);
        }

        return uris.ToArray();
    }

    public static void TryReadBool(IConfigurationSection section, string key, Action<bool> assign)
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

    public static void TryReadString(IConfigurationSection section, string key, Action<string> assign)
    {
        if (ReadString(section, key) is { } value)
        {
            assign(value);
        }
    }

    public static void TryReadInt(IConfigurationSection section, string key, Action<int> assign)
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

    public static void TryReadLong(IConfigurationSection section, string key, Action<long> assign)
    {
        var raw = section[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        if (!long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            throw new HonuaConfigurationException($"Configuration value '{section.Path}:{key}' must be a valid 64-bit integer.");
        }

        assign(parsed);
    }

    public static void TryReadTimeSpan(IConfigurationSection section, string key, Action<TimeSpan> assign)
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
