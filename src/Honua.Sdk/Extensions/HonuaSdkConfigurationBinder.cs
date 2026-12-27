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
        BindModules(section, options);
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

    private static void BindModules(IConfigurationSection section, HonuaSdkOptions options)
    {
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseGrpc), value => options.UseGrpc = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseAdmin), value => options.UseAdmin = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseGeocoding), value => options.UseGeocoding = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseOgcFeatures), value => options.UseOgcFeatures = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseOgcTiles), value => options.UseOgcTiles = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseProcesses), value => options.UseProcesses = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseWfs), value => options.UseWfs = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseGeoServices), value => options.UseGeoServices = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UsePortal), value => options.UsePortal = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseRouting), value => options.UseRouting = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseImageServer), value => options.UseImageServer = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseScenes), value => options.UseScenes = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseSpec), value => options.UseSpec = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseStac), value => options.UseStac = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseOgcRecords), value => options.UseOgcRecords = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseConsoleShare), value => options.UseConsoleShare = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseCoverages), value => options.UseCoverages = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseWcs), value => options.UseWcs = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseCog), value => options.UseCog = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseFeatureStream), value => options.UseFeatureStream = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseTemporal), value => options.UseTemporal = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseStaticMap), value => options.UseStaticMap = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UsePrinting), value => options.UsePrinting = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseZarr), value => options.UseZarr = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UsePmTiles), value => options.UsePmTiles = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseTerrain), value => options.UseTerrain = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseMapServer), value => options.UseMapServer = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseVectorTileServer), value => options.UseVectorTileServer = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseVersionManagement), value => options.UseVersionManagement = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseWms), value => options.UseWms = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseWmts), value => options.UseWmts = value);
        HonuaOptionsRegistration.TryReadBool(section, nameof(HonuaSdkOptions.UseGeoprocessingProfile), value => options.UseGeoprocessingProfile = value);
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
