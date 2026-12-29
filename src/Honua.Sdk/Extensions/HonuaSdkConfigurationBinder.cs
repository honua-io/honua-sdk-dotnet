// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using Honua.Sdk.Abstractions;
using Honua.Sdk.Grpc;
using Honua.Sdk.Internal.Http;
using Microsoft.Extensions.Configuration;

namespace Honua.Sdk.Extensions;

internal static class HonuaSdkConfigurationBinder
{
    internal static void Bind(IConfigurationSection section, HonuaSdkOptions options)
    {
        BindEndpointsAndAuth(section, options);
        BindResilience(section, options);
        HonuaModuleRegistry.BindFlags(section, options);
    }

    private static void BindEndpointsAndAuth(IConfigurationSection section, HonuaSdkOptions options)
    {
        HonuaOptionsRegistration.TryReadUri(section, nameof(HonuaSdkOptions.BaseAddress), uri => options.BaseAddress = uri);
        HonuaOptionsRegistration.TryReadUri(section, nameof(HonuaSdkOptions.GrpcBaseAddress), uri => options.GrpcBaseAddress = uri);
        TryReadEnum<HonuaGrpcTransport>(section, nameof(HonuaSdkOptions.GrpcTransport), value => options.GrpcTransport = value);
        HonuaOptionsRegistration.TryReadString(section, nameof(HonuaSdkOptions.ApiKey), value => options.ApiKey = value);
        HonuaOptionsRegistration.TryReadString(section, nameof(HonuaSdkOptions.BearerToken), value => options.BearerToken = value);
        HonuaOptionsRegistration.TryReadString(section, nameof(HonuaSdkOptions.AuthenticationAudience), value => options.AuthenticationAudience = value);

        var scopes = HonuaOptionsRegistration.ReadScopes(section);
        if (scopes is not null)
        {
            options.AuthenticationScopes = scopes;
        }
    }

    private static void BindResilience(IConfigurationSection section, HonuaSdkOptions options)
    {
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.EnableRetry), value => options.EnableRetry = value);
        HonuaOptionsRegistration.TryReadInt(section, nameof(HonuaSdkOptions.MaxRetryAttempts), value => options.MaxRetryAttempts = value);
        HonuaOptionsRegistration.TryReadTimeSpan(section, nameof(HonuaSdkOptions.Timeout), value => options.Timeout = value);
        HonuaOptionsRegistration.TryReadTimeSpan(section, nameof(HonuaSdkOptions.TotalTimeout), value => options.TotalTimeout = value);
    }

    private static void TryReadEnum<TEnum>(IConfigurationSection section, string key, Action<TEnum> assign)
        where TEnum : struct, Enum
    {
        var raw = section[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        if (!Enum.TryParse<TEnum>(raw, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
        {
            throw new HonuaConfigurationException(
                $"Configuration value '{section.Path}:{key}' must be one of: {string.Join(", ", Enum.GetNames<TEnum>())}.");
        }

        assign(parsed);
    }
}
