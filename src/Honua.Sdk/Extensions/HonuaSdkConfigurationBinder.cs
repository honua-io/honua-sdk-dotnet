// Copyright (c) Honua. All rights reserved.
// Licensed under the Apache License, Version 2.0. See LICENSE in the project root.

using System.Globalization;
using Honua.Sdk.Abstractions;
using Honua.Sdk.Grpc;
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
        TryReadUri(section, nameof(HonuaSdkOptions.BaseAddress), uri => options.BaseAddress = uri);
        TryReadUri(section, nameof(HonuaSdkOptions.GrpcBaseAddress), uri => options.GrpcBaseAddress = uri);
        TryReadEnum<HonuaGrpcTransport>(section, nameof(HonuaSdkOptions.GrpcTransport), value => options.GrpcTransport = value);
        TryReadString(section, nameof(HonuaSdkOptions.ApiKey), value => options.ApiKey = value);
        TryReadString(section, nameof(HonuaSdkOptions.BearerToken), value => options.BearerToken = value);
        TryReadString(section, nameof(HonuaSdkOptions.AuthenticationAudience), value => options.AuthenticationAudience = value);

        var scopes = ReadScopes(section);
        if (scopes is not null)
        {
            options.AuthenticationScopes = scopes;
        }
    }

    private static void BindResilience(IConfigurationSection section, HonuaSdkOptions options)
    {
        TryReadBool(section, nameof(HonuaSdkOptions.EnableRetry), value => options.EnableRetry = value);
        TryReadInt(section, nameof(HonuaSdkOptions.MaxRetryAttempts), value => options.MaxRetryAttempts = value);
        TryReadTimeSpan(section, nameof(HonuaSdkOptions.Timeout), value => options.Timeout = value);
        TryReadTimeSpan(section, nameof(HonuaSdkOptions.TotalTimeout), value => options.TotalTimeout = value);
    }

    private static void BindModules(IConfigurationSection section, HonuaSdkOptions options)
    {
        TryReadBool(section, nameof(HonuaSdkOptions.UseGrpc), value => options.UseGrpc = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseAdmin), value => options.UseAdmin = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseGeocoding), value => options.UseGeocoding = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseOgcFeatures), value => options.UseOgcFeatures = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseOgcTiles), value => options.UseOgcTiles = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseProcesses), value => options.UseProcesses = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseWfs), value => options.UseWfs = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseGeoServices), value => options.UseGeoServices = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UsePortal), value => options.UsePortal = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseRouting), value => options.UseRouting = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseImageServer), value => options.UseImageServer = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseScenes), value => options.UseScenes = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseSpec), value => options.UseSpec = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseStac), value => options.UseStac = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseOgcRecords), value => options.UseOgcRecords = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseConsoleShare), value => options.UseConsoleShare = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseCoverages), value => options.UseCoverages = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseWcs), value => options.UseWcs = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseCog), value => options.UseCog = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseFeatureStream), value => options.UseFeatureStream = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseTemporal), value => options.UseTemporal = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseStaticMap), value => options.UseStaticMap = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UsePrinting), value => options.UsePrinting = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseZarr), value => options.UseZarr = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UsePmTiles), value => options.UsePmTiles = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseTerrain), value => options.UseTerrain = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseMapServer), value => options.UseMapServer = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseVectorTileServer), value => options.UseVectorTileServer = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseVersionManagement), value => options.UseVersionManagement = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseWms), value => options.UseWms = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseWmts), value => options.UseWmts = value);
        TryReadBool(section, nameof(HonuaSdkOptions.UseGeoprocessingProfile), value => options.UseGeoprocessingProfile = value);
    }

    private static void TryReadString(IConfigurationSection section, string key, Action<string> assign)
    {
        var raw = section[key];
        if (!string.IsNullOrWhiteSpace(raw))
        {
            assign(raw);
        }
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
            throw new HonuaConfigurationException(
                $"Configuration value '{section.Path}:{key}' must be a valid absolute URI.");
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
            throw new HonuaConfigurationException(
                $"Configuration value '{section.Path}:{key}' must be a valid boolean.");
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
            throw new HonuaConfigurationException(
                $"Configuration value '{section.Path}:{key}' must be a valid integer.");
        }

        assign(parsed);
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

    private static void TryReadTimeSpan(IConfigurationSection section, string key, Action<TimeSpan> assign)
    {
        var raw = section[key];
        if (string.IsNullOrWhiteSpace(raw))
        {
            return;
        }

        if (!TimeSpan.TryParse(raw, CultureInfo.InvariantCulture, out var parsed))
        {
            throw new HonuaConfigurationException(
                $"Configuration value '{section.Path}:{key}' must be a valid TimeSpan.");
        }

        assign(parsed);
    }

    private static string[]? ReadScopes(IConfigurationSection section)
    {
        var scopesSection = section.GetSection(nameof(HonuaSdkOptions.AuthenticationScopes));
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
